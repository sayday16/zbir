# Zbir

Zbir helps a futsal group collect money for games and keep match statistics. Players use it through a Telegram bot and a Telegram Mini App that records matches live.

The project is in progress. It has the skeleton (the solution, the database, containers and CI), a read-only monobank client, the domain model with its tables, payments (game charges, statement import and payer matching), a Telegram bot that registers players, posts the weekly poll and the monthly leaders, shows debts and reminds about them, and the Mini App for teams, attendance, live match recording, statistics, balanced teams and the vote for the player of the evening. Unclear payments are reviewed with buttons in the bot, the rest is managed with worker commands.

## Architecture

Zbir is a modular monolith with two entry points and one PostgreSQL database.

```mermaid
flowchart LR
    Web[Mini App, Angular] --> Api
    Api[Zbir.Api] --> Infrastructure[Zbir.Infrastructure]
    Worker[Zbir.Worker] --> Infrastructure
    Infrastructure --> Domain[Zbir.Domain]
    Infrastructure --> Db[(PostgreSQL)]
    Infrastructure --> Queue[RabbitMQ]
    Infrastructure --> Monobank[monobank API]
    Infrastructure --> Telegram[Telegram Bot API]
```

| Project | Responsibility |
| --- | --- |
| `Zbir.Domain` | Business rules, no external dependencies |
| `Zbir.Infrastructure` | EF Core, migrations and external services |
| `Zbir.Api` | The Mini App files and API, the health check and the `migrate` command |
| `Zbir.Worker` | The Telegram bot, background jobs and the `monobank`, `payments` and `telegram` commands |
| `web` | The Mini App screens in Angular |

## Decisions

- **Migrations run as a separate one-off container.** The API and the worker start only after it succeeds, so they never race to change the schema.
- **Every member belongs to a group.** `GroupId` is a required foreign key from the first migration, which prepares the data for group isolation.
- **The database also rejects data from another group.** Games, matches and ledger entries reference members through keys that include `GroupId`, so a mistake in code cannot mix groups.
- **Scores and statistics are not stored.** They are calculated from match lineups and goals, so correcting a match corrects everything derived from it.
- **A player appears in a match once.** The primary key of a match player is the match and the member, so the same person cannot be in both teams.
- **The ledger is append-only.** Amounts are whole kopecks and a balance is the sum of entries. A mistake is fixed with a reversal, and a PostgreSQL trigger rejects updates and deletes.
- **A bank operation is counted once.** Its bank id is unique, imports of one group run one at a time, and a deferred PostgreSQL trigger rejects credits above the received amount.
- **An import is saved as a whole.** The statement is read first and stored in one transaction, so a crash leaves nothing half-imported. Every import re-reads the last three days, and known operations are skipped.
- **An unclear payment is never guessed.** It is credited only when exactly one member fits. Otherwise it waits for the organizer.
- **A payment button works only for the state it was drawn from.** Its data contains a version of the payment, and the version is compared again under the group lock. So a second press or an old copy of a card cannot credit or move the money.
- **Cash is not a statement source.** `IStatementSource` covers sources that can be read again, such as monobank. Cash goes straight to the ledger, because it has no bank id.
- **Database tests run on real PostgreSQL** through Testcontainers, not on an in-memory substitute.
- **The monobank client waits instead of failing on the rate limit.** The documented limit is one request per 60 seconds, so all requests in a process share one gate. The limit is not stored: after a restart the bank may answer 429, and the client handles it.
- **Retries are limited to three attempts.** 429, server errors and network errors are retried after `Retry-After` or 60 seconds, whichever is longer. Other errors, such as an invalid token, fail at once.
- **HTTP logging is off for monobank**, because request addresses contain jar ids.
- **The bot reads updates with long polling or gets them through a webhook.** Long polling needs no public address, so it is used on a computer and on a server. A webhook lets a free hosting put the app to sleep between updates. It is turned on with `Telegram:UseWebhook` in the API, and then the worker must be off.
- **An update is handled once.** Its id is saved in the same transaction that waits for the handler, so a repeated delivery finds it and is skipped. If the database fails in the middle, the id is not saved, and the update is handled again.
- **A webhook request must have a secret.** Telegram sends it in a header. The secret is calculated from the bot token, so there is nothing more to store. A request without it is refused before its body is read.
- **With the webhook the API does the work of the worker.** Free hosting gives one web process, so with `Telegram:UseWebhook` the API also sends messages, imports payments and queues reminders. RabbitMQ is not used there: messages go straight from the outbox. The separate worker stays for Docker Compose.
- **The API does not poll the database in this mode.** Due work runs when the app starts, after an update from Telegram, after a change of attendance, on `GET /wake`, and at the time of the next attempt from the outbox. So a free database can also sleep. A timer calls `/wake` with the `X-Wake-Key` header, and the key is set in `Wake:Key`.
- **`/live` does not touch the database, `/health` does.** A hosting checks an app every few seconds, and such a check must not keep the database awake.
- **`/balance` imports payments first** if the last import is older than five minutes. The answer waits up to ten seconds, then it shows the balance with the time of the last import.
- **A poll is reserved in the database before it is sent.** If the result of sending is unknown, the bot does not repeat it and asks the organizer. A poll that was certainly not delivered is sent again.
- **Important messages go through an outbox in PostgreSQL.** A message is saved in the same transaction as the change that caused it, and a separate job sends it. So a lost connection or a restart does not lose it. Replies to commands and buttons are sent at once, because the person can simply ask again. The poll keeps its own record.
- **RabbitMQ carries only message ids.** One job publishes the ids of due outbox messages, and another receives them and sends. The text, the status and the retry time stay in PostgreSQL. A group of 24 people does not need a queue: it was added on purpose, to learn it.
- **The database protects from duplicates, not the queue.** RabbitMQ can deliver the same id twice. The second delivery finds that the message is already taken and does nothing.
- **Messages do not depend on RabbitMQ.** If it is unavailable, the worker sends due messages straight from the database. It does the same with a message that stays in the queue for five minutes.
- **An unknown result is never repeated.** A message is marked as being sent before the call to Telegram. If the answer is lost or the process stops, it stays unconfirmed: a lost reminder is better than a duplicate. Only a message that was certainly not delivered is sent again.
- **Reminders use a fresh statement.** Payments must be imported within the last two minutes before every attempt, otherwise the worker imports them first. If the import fails, nobody is reminded by old data and the worker tries again in five minutes, until 21:00 Kyiv time.
- **Telegram accounts are linked with approval.** A player enters a full name and the organizer confirms it, so nobody can claim another person's debt.
- **The Mini App user is taken from a verified signature.** The server checks the Telegram `initData` signature on every request and never trusts a user id from the client. A signature is accepted for 24 hours.
- **A game of another group looks like a missing one.** Every request first finds the caller among the members of the group that owns the game.
- **Every recorder action has an id from the phone.** The server stores the result of each action and returns the same result when it is sent again, so a poor connection cannot add a second goal.
- **One person records at a time.** The database allows one active recording per game. If somebody else takes it over, actions that arrive later from the old phone do not change the score and wait for the organizer. A match closed by time on the old phone needs no review, because nobody pressed anything.
- **An action is saved on the phone before it is sent.** The screen applies the same match rules to the saved actions, so a match continues without internet. An action leaves the phone only after the server answers.
- **The app offers a new version itself.** The phone opens the saved version first and downloads the new one in the background. Then a banner with the "Оновити" button appears, and saved actions stay.
- **A match keeps the format it started with.** The group has a usual format, and a game can have its own until its first match. A new group format changes only games without matches, so old results stay valid.
- **Match time follows the server clock.** The app measures the difference with the phone clock, so a wrong phone clock does not change the match.
- **Recording is handed over only when everything is sent.** Otherwise two people could record the same match.
- **The app talks to Telegram without its script.** A small bridge replaces `telegram-web-app.js`, so the app does not load anything from another site and opens from the cache.
- **A server runs only images that passed CI.** A version is a commit, so the running code and its Compose files always match.
- **A restored database never repeats messages.** Everything unfinished in the copy is treated as possibly sent, because a lost reminder is better than a duplicate.
- **Outages are reported past the worker.** A stopped worker cannot send a message about itself, so a script on the server does it.
- **On a server only Caddy is public.** It gets and renews the HTTPS certificate itself. PostgreSQL, RabbitMQ and the API are reachable only inside the Docker network.

## Match rules

- The organizer sets the match length (1 to 120 minutes), the goal limit (1 to 20, or none), the players on the field (1 to 11) and the usual number of teams (2 to 4). By default a match ends when one team scores two goals or after seven minutes.
- If the opening match of 3 or 4 teams is tied when the time is over, it continues until the next goal. With 2 teams nobody sits out, so a draw is allowed and the same teams play again.
- After the time is over the recorder has 15 seconds to add a goal scored before the whistle, then the match closes.
- The winner stays and the team that has waited longest enters. After a draw, the team that has been on the field longer leaves.
- Before the start the recorder sees who begins on the field and who is on the bench. During a match a substitution says who went off and who came on. A player of a team that is not playing can also come on, for this match only: goals count for the team they came on for, and the teams of the evening do not change.
- Play time counts only on the field, to the second. A player who stays on the bench for the whole match does not get this match. Matches started before substitutions existed keep the time of the whole lineup. A match recorded without a duration has unknown play time.
- A pause stops the match clock, so it is not play time. Goals are blocked until the match continues, substitutions are allowed.
- Goals and substitutions of the current match are undone one by one, from the last one.

## Statistics rules

- A match counts for a player who was on the field in it. A match in progress does not count.
- Leaders are ranked by goals, by wins and by the longest streak: how many finished matches in a row the player took part in during one evening. Equal results share a place.
- A pair is ranked by the share of matches won together, after at least 5 matches in one team in a month, or 10 for all time.
- A game belongs to the month of its start by Kyiv time.
- The time of a match without a recorded duration is not guessed. The number of such matches is shown separately.
- In the Mini App the "Статистика" button next to the group name opens own numbers, leaders and pairs for all time or for a month.

### Monthly message

- On the 1st at 12:00 Kyiv time the bot writes the top 3 by goals and by wins for the previous month to the group chat. It is on for every connected group.
- Players with the same result share one line, and the next places are skipped. Everyone who shares the third place is shown, so a line can have more than one name.
- If the month has no finished matches, the bot writes nothing.
- If the worker was off at 12:00, it sends the message later the same day, until 21:00. After that the month is skipped.
- The database allows one message per group and month, so a restart cannot repeat it. If the result of sending is unknown, it is not repeated either. A match corrected after the message changes the Mini App, not the message.

## Player of the evening rules

- Players vote in the Mini App, on the "Гравець" tab of the game. A Telegram poll cannot limit voting to those who came or forbid a vote for oneself.
- Only players with confirmed attendance vote and can be chosen. Everyone has one vote, not for oneself, and can change it until the end.
- Voting opens two hours after the start of the game, when attendance is confirmed for at least three players. It ends the next day at 20:00 Kyiv time. If attendance is not confirmed by then, there is no voting.
- Votes are secret. The Mini App never shows who voted for whom, even to the organizer. Until the end it shows only how many people voted. The database keeps the votes, so that each one counts once.
- The most votes win, and a draw shares the title. If fewer than three people voted, there is no winner.
- If attendance is revoked, the votes by this player and for this player do not count. The result is always calculated from the votes, so a correction changes it in the Mini App, but not in the message that was already sent.
- The bot writes to the group chat when voting opens and when there is a winner, once for each. If the worker was off at 20:00, the result is sent the same evening until 21:00, later it is only in the Mini App.

## Balanced teams rules

- On the "Склади" tab the organizer can ask for balanced teams with the "Запропонувати склади" button. The proposal only fills the draft: the organizer changes it if needed and saves it as usual.
- The proposal includes everyone who voted "+" in the poll and everyone the organizer added to the draft by hand. Players copied from the lineups of the previous game are not counted as added by hand.
- Strength is half the share of matches won and half the goals per match, for all time. Both are compared with the group average and scaled by how much players differ, so goals and wins weigh the same.
- A newcomer is an average player. With few matches the estimate stays close to the average, as if everyone had ten more average matches.
- Team sizes differ by one player at most. Teams are compared by average strength.
- Pressing the button again gives another split that is almost as even, so teams are not the same every week. If only one split is even, it stays.
- After the first match of the evening teams are changed only by hand.
- Nobody sees the strength of players, and the API does not return it.

## Payment rules

- A payment goes to the balance at once. A game is charged only when attendance is confirmed, 20 UAH by default. If a game is cancelled, the money stays for the next one.
- Debt and prepayment carry over, because a balance is the sum of all entries.
- A payer is matched by a signature confirmed earlier or by the same full name, in Cyrillic or Latin and in any word order. Similar names are only suggested.
- The organizer gets a private card for every new unclear payment, with similar members, the full list and "Не за футзал" to skip it. `/payments` shows the waiting ones again. Only the organizer can press these buttons.
- After choosing a member the organizer decides whether to remember the signature or credit the payment only this time.
- A resolved card has the "Змінити" button. It moves the payment with a reversal. A payment is split only with the worker command.
- A group can turn full name matching off. Then the organizer confirms the first payment of every signature.
- A signature confirmed for two members always goes to the organizer.
- A top-up from the jar owner's own card (`З Чорної картки`) is credited to the owner.
- The organizer can split a payment, move it to another member or ignore it. Corrections are reversals.
- Withdrawals and other currencies are ignored. Operations on hold are imported after they settle.

## Reminder rules

- Reminders are off until the organizer sets a day and a time. They go to private chats, so nobody sees the debts of others.
- While the group has payments waiting for review, the bot asks the organizer to resolve them, once a day, and reminds nobody.
- The database allows one reminder per member a day and one outbox message per reminder.
- Before a repeated attempt the bot checks the payments and the debt again. If the debt is paid or reminders are turned off, the reminder is cancelled.
- When all reminders are finished, the organizer gets one list: who was not reminded and for whom the result is unknown.
- A round that could not finish by 21:00 is skipped until the next week.
- A group without a jar needs no statement, because its payments are recorded by hand.

## Outbox rules

- A message that was certainly not delivered is sent again after 1, 5 and 15 minutes, then every 30 minutes. If Telegram asks to wait longer, all messages wait.
- Reminders, requests to review payments, the monthly message and the result of voting stop at 21:00 Kyiv time. The message about open voting stops when voting ends. Other messages stop after 24 hours.
- If the person blocked the bot, the message is not repeated.
- If the group chat became a supergroup, the message is sent to the new chat.
- Messages stay in the `OutboxMessages` table with the status and the reason. The worker also writes failures to its log.

| Status | Meaning |
| --- | --- |
| 1 | Waiting |
| 2 | Being sent |
| 3 | Sent |
| 4 | Unconfirmed, not repeated |
| 5 | Rejected by Telegram, for example the bot is blocked |
| 6 | Expired |
| 7 | Cancelled |

## Run

Requirements: Docker with Compose.

1. Copy `.env.example` to `.env` and set your own `POSTGRES_PASSWORD` and `RABBITMQ_PASSWORD`. Use only letters and digits in the RabbitMQ password, because it is a part of an address.
2. Start everything:

   ```bash
   docker compose up -d --build
   ```

3. Open <http://localhost:8080/health>. The expected response is `Healthy`.

PostgreSQL is available on `localhost:5434`. The password is applied when the database volume is first created.

RabbitMQ is available on `localhost:5672`, and its page is on <http://localhost:15672> with the user `zbir`. Its password is also applied only when its volume is first created.

## Read a monobank jar

Requirements: .NET 10 SDK and a personal token from <https://api.monobank.ua/>. The token is meant for your own accounts only.

1. Save the token to user secrets in PowerShell. The input is hidden:

   ```powershell
   dotnet user-secrets set "Monobank:Token" ([Net.NetworkCredential]::new('', (Read-Host 'Monobank token' -AsSecureString)).Password) --project src/Zbir.Worker | Out-Null
   ```

2. List your jars and copy the id you need:

   ```bash
   dotnet run --project src/Zbir.Worker -- monobank jars
   ```

3. Wait a minute and print the jar statement for the last 31 days, or pass the number of days:

   ```bash
   dotnet run --project src/Zbir.Worker -- monobank statement <jarId> 7
   ```

The output contains real names. Do not commit or share it.

## Manage payments

Requirements: .NET 10 SDK, the database from [Run](#run) and the monobank token for `import`.

1. Save the connection string with your `POSTGRES_PASSWORD` to user secrets in PowerShell. The input is hidden:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:Zbir" ("Host=localhost;Port=5434;Database=zbir;Username=zbir;Password=" + [Net.NetworkCredential]::new('', (Read-Host 'Database password' -AsSecureString)).Password) --project src/Zbir.Worker | Out-Null
   ```

2. Create a group and members with full names. Each command prints an id for the next ones:

   ```bash
   dotnet run --project src/Zbir.Worker -- payments group-add "Test Futsal"
   dotnet run --project src/Zbir.Worker -- payments member-add <groupId> "Андрій Тестовий"
   ```

3. Connect the jar, import payments and resolve the unclear ones:

   ```bash
   dotnet run --project src/Zbir.Worker -- payments jar-connect <groupId> <jarId> <ownerMemberId> 2026-12-23
   dotnet run --project src/Zbir.Worker -- payments import <groupId>
   dotnet run --project src/Zbir.Worker -- payments waiting <groupId>
   dotnet run --project src/Zbir.Worker -- payments assign <transactionId> <memberId>
   ```

   Add `--once` when a person pays for someone else, so that the signature is not remembered. To split a payment, pass `<memberId>=<amount>` for each member.

4. Confirm who came to a game and see the balances:

   ```bash
   dotnet run --project src/Zbir.Worker -- payments game-add <groupId> 2026-12-24T19:00
   dotnet run --project src/Zbir.Worker -- payments attend <gameId> <memberId> <memberId>
   dotnet run --project src/Zbir.Worker -- payments balances <groupId>
   ```

Run `payments` without arguments to see all commands. Use `cash` only for money that did not go through the jar, otherwise it is counted twice.

## Run the Telegram bot

Requirements: everything from [Manage payments](#manage-payments) and a bot created with [@BotFather](https://t.me/BotFather).

1. Save the bot token to user secrets in PowerShell. The input is hidden:

   ```powershell
   dotnet user-secrets set "Telegram:Token" ([Net.NetworkCredential]::new('', (Read-Host 'Telegram token' -AsSecureString)).Password) --project src/Zbir.Worker | Out-Null
   ```

2. Set the weekly poll and the game in Kyiv time, then get a one-time code:

   ```bash
   dotnet run --project src/Zbir.Worker -- telegram schedule <groupId> Sunday 15:00 Monday 20:00
   dotnet run --project src/Zbir.Worker -- telegram code <groupId>
   ```

3. Start the worker:

   ```bash
   dotnet run --project src/Zbir.Worker
   ```

4. Add the bot to the group chat and send the printed `/connect` message there. Whoever sends it becomes the organizer.
5. Every player presses the join button, sends a full name and confirms it. The organizer approves it in a private chat with the bot.

6. Turn on weekly reminders about debts, in Kyiv time and before 21:00. With the monobank token the command also saves the public link of the jar for the message. Use `off` instead of the day and time to stop them:

   ```bash
   dotnet run --project src/Zbir.Worker -- telegram reminders <groupId> Tuesday 13:00
   ```

7. Optional: send messages through RabbitMQ. Start it, save its address with your `RABBITMQ_PASSWORD` and restart the worker. Without the address the worker sends messages straight from the database:

   ```powershell
   docker compose up -d --wait rabbitmq
   dotnet user-secrets set "ConnectionStrings:RabbitMq" ("amqp://zbir:" + [Net.NetworkCredential]::new('', (Read-Host 'RabbitMQ password' -AsSecureString)).Password + "@localhost:5672") --project src/Zbir.Worker | Out-Null
   ```

| Command | Where | Result |
| --- | --- | --- |
| `/balance` | Private chat | Debt and the time of the last payment import |
| `/requests` | Private chat, organizer | Players waiting for approval |
| `/payments` | Private chat, organizer | Payments waiting for review, up to 10 cards at once |
| `/join` | Group chat | The join button for new players |
| `/poll` | Group chat, organizer | The poll for the next game now |

The worker posts a missed poll after it starts again, if the game has not begun. With a monobank token it also imports payments every five minutes. Run only one worker with the same bot token.

For Docker Compose, set `TELEGRAM_TOKEN`, `MONOBANK_TOKEN` and `MINI_APP_URL` in `.env`.

## Run the Mini App

Requirements: everything from [Run the Telegram bot](#run-the-telegram-bot), Node.js 24 and an [ngrok](https://ngrok.com/) account. Telegram opens only HTTPS addresses, and ngrok gives one to the local API.

1. Build the screens. They are placed in `src/Zbir.Api/wwwroot`:

   ```bash
   npm ci --prefix web
   npm run build --prefix web
   ```

2. Save the connection string and the bot token as described above, then start the API:

   ```bash
   dotnet run --project src/Zbir.Api
   ```

3. In another terminal, open the tunnel:

   ```bash
   ngrok http 5254
   ```

4. Save the address of the tunnel in PowerShell and restart the worker:

   ```powershell
   dotnet user-secrets set "MiniApp:Url" (Invoke-RestMethod http://127.0.0.1:4040/api/tunnels).tunnels[0].public_url --project src/Zbir.Worker
   ```

5. Open a private chat with the bot and press the "Гра" button. On the first visit ngrok shows its own page, press "Visit Site".

The free ngrok plan allows 20,000 requests a month. An open app asks for updates every 15 seconds, about 500 requests in two hours.

Saved actions belong to the address, so keep the same one during a game. An open app keeps working without internet. Telegram itself needs internet to open the app from the chat.

## Run on Render and Neon

This way is free and needs no server. `render.yaml` describes one web service on [Render](https://render.com/), and the database is on [Neon](https://neon.com/). The free service sleeps after 15 minutes without requests, so the first answer after a pause takes longer. Nothing is lost during sleep: Telegram repeats updates, and missed messages are sent after waking up.

The API does the work of the worker here, without RabbitMQ. Never run a worker with the same bot token at the same time: it removes the webhook and takes the updates.

1. Create a separate bot with [@BotFather](https://t.me/BotFather).

2. Create a Neon project only for Zbir: PostgreSQL 17, a region in Frankfurt. In the settings of the compute set both the minimum and the maximum size to 0.25 CU, otherwise the free hours end sooner. Press Connect, turn connection pooling off and copy the address that starts with `postgresql://`.

3. In Render choose New, then Blueprint, and select this repository. Render asks for three secrets: `ConnectionStrings__Zbir` is the address from Neon, `Telegram__Token` is the token of the bot, and `Monobank__Token` is the personal token of the bank. The tables are created on the first start.

4. Open `https://<your service>.onrender.com/health`. The expected response is `Healthy`.

5. Create two jobs on [cron-job.org](https://cron-job.org/), both with the time zone Europe/Kyiv:

   | Job | Address | When | Header |
   | --- | --- | --- | --- |
   | Wake up and work | `/wake` | Every day, 8:00 to 22:59, at minutes 58 and 1 | `X-Wake-Key` with the value of `Wake__Key` from the Render settings |
   | Stay awake during the game | `/live` | On the day of the game, 19:30 to 23:50, every 10 minutes | None |

   Minute 58 wakes the app, and minute 1 runs what is due, so a poll planned for 15:00 is sent at 15:01. The first request of a pair may fail with a timeout while the app starts, and this is normal. Plan the poll, the game and reminders on the hour.

6. Follow [Launch a group](#launch-a-group), but run the commands on your computer. First enter the address of the Neon database in the same PowerShell window. The input is hidden, and the address is forgotten when the window is closed:

   ```powershell
   $env:ConnectionStrings__Zbir = [Net.NetworkCredential]::new('', (Read-Host 'Neon address' -AsSecureString)).Password
   ```

   Then use `dotnet run --project src/Zbir.Worker --` instead of `docker compose run --rm worker`, always with a command after it. Without a command it starts the worker.

Render publishes a new version after CI passes on `main`. Do not merge during a game.

### Free limits

| Limit | Expected use |
| --- | --- |
| Render: 750 hours a month for all free services of the account | About 240 hours |
| Neon: 100 CU-hours a month for the project | About 35 CU-hours |

The use depends on how often people open the app. If the Neon hours end, the database stops until the next month, so check them in the middle of the first month. Render charges for extra traffic if a payment card is added, and stops free services if it is not.

### Backups of the remote database

Neon keeps the history of a free project for six hours only. The script saves a daily copy to `Zbir-backups` in your user folder on Windows. It needs Docker Desktop. The address of the database is encrypted for your Windows user:

```powershell
.\backup-remote.ps1 connect
.\backup-remote.ps1 schedule
```

The last 14 copies are kept. They contain names, debts and Telegram ids, so keep them private. To return to a copy, stop the service in Render, create a new empty Neon database, and restore the copy into it:

```powershell
.\backup-remote.ps1 restore zbir-20270104-100000.dump
```

Then set `ConnectionStrings__Zbir` in PowerShell to the new address as in step 6, run `dotnet run --project src/Zbir.Worker -- telegram restored`, change the address in Render and start the service.

### Return to a computer or a server

Stop the service in Render first. The worker removes the webhook when it starts, and nothing else is needed. The same Neon database can be used.

## Run on a server

The server settings are in `compose.production.yaml`. They add HTTPS, close the ports of the database and the queue, start everything again after a reboot, and limit memory and logs. The server does not build anything: after every merge to `main` CI checks the code and publishes images for x64 and Arm to the GitHub Container Registry, tagged with the commit.

Requirements: a Linux server (x64 or Arm) with at least 2 GB of memory, Docker with Compose, open ports 80 and 443, and a domain that points to the server. A free [DuckDNS](https://www.duckdns.org/) subdomain is enough. Use a separate bot, because only one worker can run with the same bot token.

1. Clone the repository and create the settings, readable only by you:

   ```bash
   git clone https://github.com/sayday16/zbir.git
   cd zbir
   install -m 600 .env.production.example .env
   ```

2. Fill in every line of `.env` except `ZBIR_VERSION`, which the script sets. `SITE_DOMAIN` is the domain without `https://`. Use only letters and digits in the RabbitMQ password. Compose does not start while a value is missing.

3. Start everything:

   ```bash
   ./deploy.sh update
   ```

4. Open `https://<your domain>/health`. The expected response is `Healthy`. Caddy needs up to a minute to get the first certificate.

The database is new and empty. The worker commands run in a one-off container, for example:

```bash
docker compose run --rm worker payments group-add "Futsal"
```

| Command | Result |
| --- | --- |
| `./deploy.sh update` | Starts the latest version from `main` and waits until it is healthy |
| `./deploy.sh rollback` | Returns to the version that ran before |

If the images are not published yet, `update` changes nothing. `rollback` keeps the data and refuses to run when the versions have different migrations, because the old code may not work with the new tables.

### Launch a group

1. Stop the worker on your computer before the server starts with the same monobank token, because the bank allows one request a minute. Check that every player agrees that the group sees their statistics.

2. Create the group and yourself as a member, then find the jar. Every command prints an id for the next ones:

   ```bash
   docker compose run --rm worker payments group-add "Futsal"
   docker compose run --rm worker payments member-add <groupId> "Андрій Тестовий"
   docker compose run --rm worker monobank jars
   docker compose run --rm worker payments jar-connect <groupId> <jarId> <memberId> 2027-01-04
   ```

   Use your full name, so that your join request in Telegram is linked to this member. Everybody starts with a zero balance, and payments are counted from the given date.

3. Set the weekly poll and the game, then get a one-time code:

   ```bash
   docker compose run --rm worker telegram schedule <groupId> Sunday 15:00 Monday 20:00
   docker compose run --rm worker telegram code <groupId>
   ```

   If the time of the poll has already passed this week and the game has not started, the poll is posted right after the group is connected.

4. Add the bot to the group chat and send the printed `/connect` message there. Whoever sends it becomes the organizer. Press Start in a private chat with the bot and join like every other player.

5. Turn on reminders about debts, after the players know about them:

   ```bash
   docker compose run --rm worker telegram reminders <groupId> Tuesday 13:00
   ```

6. Turn on nightly backups and messages about outages, as described below.

### Backups

Turn on a backup every night, at 01:30 by the server clock:

```bash
./backup.sh schedule
```

| Command | Result |
| --- | --- |
| `./backup.sh create` | Saves a copy of the database to `backups` now |
| `./backup.sh restore <file>` | Replaces the data with a copy, after a confirmation |

The last 14 nightly copies are kept. `./deploy.sh` also saves a copy before every change of version, and `restore` saves the current data first. The copy is restored into a separate database and replaces the current one only when everything succeeded.

An old copy does not know which messages were sent after it. So after a restore unfinished messages are not repeated, reminders and the monthly message that were due today are skipped, and the bot asks the organizer about the poll.

The copies contain names, debts and Telegram ids, so keep them private. Download them to your computer regularly, because a copy on the same server does not help if the server is lost:

```bash
scp "<user>@<your domain>:zbir/backups/*.dump" .
```

### Outage messages

Turn on a check every 5 minutes. The organizer of the group with the jar gets a test message at once:

```bash
./watch.sh schedule
```

The worker is healthy when it has received an answer from Telegram and looked through the outbox within the last 5 minutes. After two bad checks in a row the organizer gets one message, and one more when everything works again. Usually this takes 5 to 15 minutes. The message goes past the worker, straight from the server to Telegram.

It cannot report that the whole server is off, that the server has no internet, or that the bot token is wrong. The result of the last check is in `watch.log`, and `docker compose ps` shows the state of the worker. Run `schedule` again if the organizer changes.

### Check the monobank webhook

Payments are imported every five minutes. The bank can also report operations at once, but its documentation does not say whether this works for jars. This check changes nothing in the database:

```bash
docker compose run --rm --name webhook-check worker monobank webhook-check <jarId>
```

Wait until the command asks for a top-up, then ask somebody to send any amount to the jar. The command prints `The jar` with the amount if the bank reports it. For your other accounts it prints only `Another account`. Press Ctrl+C to finish: the webhook is removed, which takes up to a minute. If a webhook of another service is already set, the command refuses to replace it.

### Domain

Keep the same domain: actions saved on phones without internet belong to it.

## Mini App API

The API reads the same `Telegram:Token` as the worker. Without it nobody can sign in. Every request needs the header `Authorization: tma <initData>`. Errors contain a stable `code`.

| Request | Who | Result |
| --- | --- | --- |
| `GET /api/groups` | Member | Own groups |
| `GET /api/groups/{groupId}/games` | Member | The last 20 games |
| `GET /api/groups/{groupId}/chat` | Organizer | People in the chat without this bot, and joined members |
| `GET /api/groups/{groupId}/statistics?month=2027-01` | Member | Players, leaders and pairs of a month by Kyiv time, or of all time without `month` |
| `PUT /api/groups/{groupId}/format` | Organizer | Sets the usual match format and number of teams |
| `GET /api/games/{gameId}` | Member | Teams, matches, the next pair and the current recorder |
| `PUT /api/games/{gameId}/teams` | Organizer | Sets 2 to 4 lineups |
| `PUT /api/games/{gameId}/format` | Organizer | Sets the format of one game before its first match |
| `POST /api/games/{gameId}/attendance` | Organizer | Confirms who came and charges them, after the game starts |
| `DELETE /api/games/{gameId}/attendance/{memberId}` | Organizer | Revokes attendance and reverses the charge |
| `POST /api/games/{gameId}/matches` | Organizer | Adds a match after the game |
| `PUT /api/games/{gameId}/matches/{matchId}` | Organizer | Corrects a finished match |
| `POST /api/games/{gameId}/recording` | Sitting player, any player when there are 2 teams, organizer | Takes the recording, `takesOver` confirms taking it from another person |
| `POST /api/games/{gameId}/recording/{sessionId}/actions` | Current recorder | Sends up to 100 actions in order |
| `GET /api/games/{gameId}/late-actions` | Organizer | Actions that arrived after a takeover |
| `POST /api/games/{gameId}/late-actions/{actionId}/review` | Organizer | Marks a late action as reviewed |

Recorder actions are `startMatch`, `scoreGoal`, `undoGoal`, `substitute`, `undoSubstitution`, `pauseMatch`, `resumeMatch`, `finishByTime`, `cancelMatch`, `movePlayer` and `handOver`.

## Test

Requirements: .NET 10 SDK, Node.js 24 and a running Docker engine.

```bash
dotnet test Zbir.slnx
npm test --prefix web
```

## Add a migration

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Zbir.Infrastructure --output-dir Persistence/Migrations
```

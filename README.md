# Zbir

Zbir helps a futsal group collect money for games and keep match statistics. Players use it through a Telegram bot. The server for a Telegram Mini App that records matches is ready, its screen is next.

The project is in progress. It has the skeleton (the solution, the database, containers and CI), a read-only monobank client, the domain model with its tables, payments (game charges, statement import and payer matching), a Telegram bot that registers players, posts the weekly poll and shows debts, and the Mini App API for teams, attendance and live match recording. Payments are managed with worker commands for now. There are no screens yet.

## Architecture

Zbir is a modular monolith with two entry points and one PostgreSQL database.

```mermaid
flowchart LR
    Api[Zbir.Api] --> Infrastructure[Zbir.Infrastructure]
    Worker[Zbir.Worker] --> Infrastructure
    Infrastructure --> Domain[Zbir.Domain]
    Infrastructure --> Db[(PostgreSQL)]
    Infrastructure --> Monobank[monobank API]
    Infrastructure --> Telegram[Telegram Bot API]
```

| Project | Responsibility |
| --- | --- |
| `Zbir.Domain` | Business rules, no external dependencies |
| `Zbir.Infrastructure` | EF Core, migrations and external services |
| `Zbir.Api` | The Mini App API, the health check and the `migrate` command |
| `Zbir.Worker` | The Telegram bot, background jobs and the `monobank`, `payments` and `telegram` commands |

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
- **Cash is not a statement source.** `IStatementSource` covers sources that can be read again, such as monobank. Cash goes straight to the ledger, because it has no bank id.
- **Database tests run on real PostgreSQL** through Testcontainers, not on an in-memory substitute.
- **The monobank client waits instead of failing on the rate limit.** The documented limit is one request per 60 seconds, so all requests in a process share one gate. The limit is not stored: after a restart the bank may answer 429, and the client handles it.
- **Retries are limited to three attempts.** 429, server errors and network errors are retried after `Retry-After` or 60 seconds, whichever is longer. Other errors, such as an invalid token, fail at once.
- **HTTP logging is off for monobank**, because request addresses contain jar ids.
- **The bot reads updates with long polling.** It needs no public address. An update is confirmed after it is handled, and it is retried while the database is unavailable.
- **A poll is reserved in the database before it is sent.** If the result of sending is unknown, the bot does not repeat it and asks the organizer. A poll that was certainly not delivered is sent again.
- **Telegram accounts are linked with approval.** A player enters a full name and the organizer confirms it, so nobody can claim another person's debt.
- **The Mini App user is taken from a verified signature.** The server checks the Telegram `initData` signature on every request and never trusts a user id from the client. A signature is accepted for 24 hours.
- **A game of another group looks like a missing one.** Every request first finds the caller among the members of the group that owns the game.
- **Every recorder action has an id from the phone.** The server stores the result of each action and returns the same result when it is sent again, so a poor connection cannot add a second goal.
- **One person records at a time.** The database allows one active recording per game. If somebody else takes it over, actions that arrive later from the old phone do not change the score and wait for the organizer.

## Match rules

- A match ends when one team scores two goals or after seven minutes.
- If the opening match is tied after seven minutes, it continues until the next goal.
- The winner stays and the team that has waited longest enters. After a draw, the team that has been on the field longer leaves.
- Play time counts for the whole lineup, including a substitute. A match recorded without a duration has unknown play time.

## Payment rules

- A payment goes to the balance at once. A game is charged only when attendance is confirmed, 20 UAH by default. If a game is cancelled, the money stays for the next one.
- Debt and prepayment carry over, because a balance is the sum of all entries.
- A payer is matched by a signature confirmed earlier or by the same full name, in Cyrillic or Latin and in any word order. Similar names are only suggested.
- A group can turn full name matching off. Then the organizer confirms the first payment of every signature.
- A signature confirmed for two members always goes to the organizer.
- A top-up from the jar owner's own card (`З Чорної картки`) is credited to the owner.
- The organizer can split a payment, move it to another member or ignore it. Corrections are reversals.
- Withdrawals and other currencies are ignored. Operations on hold are imported after they settle.

## Run

Requirements: Docker with Compose.

1. Copy `.env.example` to `.env` and set your own `POSTGRES_PASSWORD`.
2. Start everything:

   ```bash
   docker compose up -d --build
   ```

3. Open <http://localhost:8080/health>. The expected response is `Healthy`.

PostgreSQL is available on `localhost:5434`. The password is applied when the database volume is first created.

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

| Command | Where | Result |
| --- | --- | --- |
| `/balance` | Private chat | Debt and the time of the last payment import |
| `/requests` | Private chat, organizer | Players waiting for approval |
| `/join` | Group chat | The join button for new players |
| `/poll` | Group chat, organizer | The poll for the next game now |

The worker posts a missed poll after it starts again, if the game has not begun. With a monobank token it also imports payments every five minutes. Run only one worker with the same bot token.

For Docker Compose, set `TELEGRAM_TOKEN` and `MONOBANK_TOKEN` in `.env`.

## Mini App API

The API reads the same `Telegram:Token` as the worker. Without it nobody can sign in. Every request needs the header `Authorization: tma <initData>`. Errors contain a stable `code`.

| Request | Who | Result |
| --- | --- | --- |
| `GET /api/groups` | Member | Own groups |
| `GET /api/groups/{groupId}/games` | Member | The last 20 games |
| `GET /api/games/{gameId}` | Member | Teams, matches, the next pair and the current recorder |
| `PUT /api/games/{gameId}/teams` | Organizer | Sets 3 or 4 lineups |
| `POST /api/games/{gameId}/attendance` | Organizer | Confirms who came and charges them, after the game starts |
| `DELETE /api/games/{gameId}/attendance/{memberId}` | Organizer | Revokes attendance and reverses the charge |
| `POST /api/games/{gameId}/matches` | Organizer | Adds a match after the game |
| `PUT /api/games/{gameId}/matches/{matchId}` | Organizer | Corrects a finished match |
| `POST /api/games/{gameId}/recording` | Sitting player, organizer | Takes the recording, `takesOver` confirms taking it from another person |
| `POST /api/games/{gameId}/recording/{sessionId}/actions` | Current recorder | Sends up to 100 actions in order |
| `GET /api/games/{gameId}/late-actions` | Organizer | Actions that arrived after a takeover |
| `POST /api/games/{gameId}/late-actions/{actionId}/review` | Organizer | Marks a late action as reviewed |

Recorder actions are `startMatch`, `scoreGoal`, `undoGoal`, `finishByTime`, `cancelMatch`, `movePlayer` and `handOver`.

## Test

Requirements: .NET 10 SDK and a running Docker engine.

```bash
dotnet test Zbir.slnx
```

## Add a migration

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Zbir.Infrastructure --output-dir Persistence/Migrations
```

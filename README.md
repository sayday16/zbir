# Zbir

Zbir helps a futsal group collect money for games and keep match statistics. Players will use it through a Telegram bot and a Telegram Mini App.

The project is in progress. It has the skeleton (the solution, the database, containers and CI), a read-only monobank client and the domain model with its tables. Payments are not imported yet, and there are no endpoints or screens for games.

## Architecture

Zbir is a modular monolith with two entry points and one PostgreSQL database.

```mermaid
flowchart LR
    Api[Zbir.Api] --> Infrastructure[Zbir.Infrastructure]
    Worker[Zbir.Worker] --> Infrastructure
    Infrastructure --> Domain[Zbir.Domain]
    Infrastructure --> Db[(PostgreSQL)]
    Infrastructure --> Monobank[monobank API]
```

| Project | Responsibility |
| --- | --- |
| `Zbir.Domain` | Business rules, no external dependencies |
| `Zbir.Infrastructure` | EF Core, migrations and external services |
| `Zbir.Api` | HTTP endpoints and the `migrate` command |
| `Zbir.Worker` | Background jobs and the `monobank` command |

## Decisions

- **Migrations run as a separate one-off container.** The API and the worker start only after it succeeds, so they never race to change the schema.
- **Every member belongs to a group.** `GroupId` is a required foreign key from the first migration, which prepares the data for group isolation.
- **The database also rejects data from another group.** Games, matches and ledger entries reference members through keys that include `GroupId`, so a mistake in code cannot mix groups.
- **Scores and statistics are not stored.** They are calculated from match lineups and goals, so correcting a match corrects everything derived from it.
- **A player appears in a match once.** The primary key of a match player is the match and the member, so the same person cannot be in both teams.
- **The ledger is append-only.** Amounts are whole kopecks and a balance is the sum of entries. A mistake is fixed with a reversal, and a PostgreSQL trigger rejects updates and deletes.
- **Database tests run on real PostgreSQL** through Testcontainers, not on an in-memory substitute.
- **The monobank client waits instead of failing on the rate limit.** The documented limit is one request per 60 seconds, so all requests in a process share one gate. The limit is not stored: after a restart the bank may answer 429, and the client handles it.
- **Retries are limited to three attempts.** 429, server errors and network errors are retried after `Retry-After` or 60 seconds, whichever is longer. Other errors, such as an invalid token, fail at once.
- **HTTP logging is off for monobank**, because request addresses contain jar ids.

## Match rules

- A match ends when one team scores two goals or after seven minutes.
- If the opening match is tied after seven minutes, it continues until the next goal.
- The winner stays and the team that has waited longest enters. After a draw, the team that has been on the field longer leaves.
- Play time counts for the whole lineup, including a substitute. A match recorded without a duration has unknown play time.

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

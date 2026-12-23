# Zbir

Zbir helps a futsal group collect money for games and keep match statistics. Players will use it through a Telegram bot and a Telegram Mini App.

The project is in progress. It has the skeleton (the solution, the database, containers and CI) and a read-only monobank client. Payments are not imported yet.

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
- **Database tests run on real PostgreSQL** through Testcontainers, not on an in-memory substitute.
- **The monobank client waits instead of failing on the rate limit.** The documented limit is one request per 60 seconds, so all requests in a process share one gate. The limit is not stored: after a restart the bank may answer 429, and the client handles it.
- **Retries are limited to three attempts.** 429, server errors and network errors are retried after `Retry-After` or 60 seconds, whichever is longer. Other errors, such as an invalid token, fail at once.
- **HTTP logging is off for monobank**, because request addresses contain jar ids.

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

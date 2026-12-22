# Zbir

Zbir helps a futsal group collect money for games and keep match statistics. Players will use it through a Telegram bot and a Telegram Mini App.

The project is in progress. The current stage is the skeleton: the solution, the database, containers and CI.

## Architecture

Zbir is a modular monolith with two entry points and one PostgreSQL database.

```mermaid
flowchart LR
    Api[Zbir.Api] --> Infrastructure[Zbir.Infrastructure]
    Worker[Zbir.Worker] --> Infrastructure
    Infrastructure --> Domain[Zbir.Domain]
    Infrastructure --> Db[(PostgreSQL)]
```

| Project | Responsibility |
| --- | --- |
| `Zbir.Domain` | Business rules, no external dependencies |
| `Zbir.Infrastructure` | EF Core, migrations and external services |
| `Zbir.Api` | HTTP endpoints and the `migrate` command |
| `Zbir.Worker` | Background jobs |

## Decisions

- **Migrations run as a separate one-off container.** The API and the worker start only after it succeeds, so they never race to change the schema.
- **Every member belongs to a group.** `GroupId` is a required foreign key from the first migration, which prepares the data for group isolation.
- **Database tests run on real PostgreSQL** through Testcontainers, not on an in-memory substitute.

## Run

Requirements: Docker with Compose.

1. Copy `.env.example` to `.env` and set your own `POSTGRES_PASSWORD`.
2. Start everything:

   ```bash
   docker compose up -d --build
   ```

3. Open <http://localhost:8080/health>. The expected response is `Healthy`.

PostgreSQL is available on `localhost:5434`. The password is applied when the database volume is first created.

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

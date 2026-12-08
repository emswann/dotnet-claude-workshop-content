# BookTracker

ASP.NET Core 10 **Minimal API** for tracking books and reading progress, backed by EF Core 10.
Sample app for the *.NET AI with Claude* workshop — it evolves across every lab.

## Stack

- C# / .NET 10 · ASP.NET Core 10 Minimal API (no controllers)
- EF Core 10 · SQLite (dev) — see `appsettings.json` for the connection string
- xUnit for tests

## Commands

```bash
dotnet build                                   # build the solution
dotnet test                                    # run the xUnit tests
dotnet run --project BookTracker.Api           # run the API (OpenAPI at /openapi)

# migrations (EF Core CLI; run from src/BookTracker)
dotnet ef migrations add <Name> --project BookTracker.Data --startup-project BookTracker.Api
dotnet ef database update      --project BookTracker.Data --startup-project BookTracker.Api
```

## Architecture

Four projects, with a deliberate dependency direction:

- **BookTracker.Core** — entities, DTOs, repository interfaces, services (interfaces and
  implementations), domain logic. Depends on nothing.
- **BookTracker.Data** — EF Core `DbContext`, migrations, seed, repository implementations. → Core.
- **BookTracker.Api** — Minimal API endpoints, DI, request/response mapping. → Core, Data.
- **BookTracker.Tests** — xUnit. → all of the above.

Endpoints are grouped under `BookTracker.Api/Endpoints/`. Data access lives in
`BookTracker.Data`. Keep the dependency direction intact.

## Conventions

Path-scoped conventions live in `.claude/rules/` (loaded automatically when Claude works in the
matching files): `api-endpoints.md`, `data-access.md`.

## Conventions in code

- **Time:** never read the system clock directly (`DateTime.UtcNow`, `DateTimeOffset.UtcNow`, etc.).
  Inject `TimeProvider` (registered as `TimeProvider.System`) and call `GetUtcNow()`; tests pass a
  fake clock. Dates use UTC.
- **Deletes are soft:** `Book` and `Author` are never removed — `DeleteAsync` sets `DeletedAt`, and
  global query filters in `BookTrackerDbContext` hide deleted rows. Don't call `Remove()` on them, and
  give new entities that belong to a book a matching filter. See `specs/soft-delete.md`.

## Notes

- The starter has intentional gaps (missing validation, a string-built SQL search, etc.) — they're
  there to find and fix, not to copy.

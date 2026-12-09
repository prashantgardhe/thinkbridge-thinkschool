# Day 3 · Piece 7 — Real SQL Server in tests and CI with Testcontainers

Piece 6 tested against in-memory SQLite. SQLite is forgiving in ways production isn't: it ignores
column lengths, compares text byte-for-byte, lets one writer in at a time, and stores timestamps
as text. This piece runs the same integration tests against a **real SQL Server 2022** in Docker,
started by **Testcontainers**, locally and in GitHub Actions.

## 1. The task and where each requirement is implemented

| Requirement | Where |
|---|---|
| Add `Testcontainers.MsSql` | `tests/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj` (4.17.0) |
| Start a SQL Server 2022 container before any test, tear it down after | `Infrastructure/SqlServerFixture.cs`: xUnit **collection fixture** (`IAsyncLifetime`), image `mcr.microsoft.com/mssql/server:2022-latest` |
| Connection string comes from the container | `SqlServerFixture.NewDatabaseConnectionString()` builds on `container.GetConnectionString()` |
| WebApplicationFactory uses the Testcontainers connection string | `QuotesApiFactory.ConfigureWebHost`: `UseSetting("ConnectionStrings:Quotes", <container connection string>)` |
| Apply migrations on startup | the app's own `Database.MigrateAsync()` in `Program.cs`, verified by `DatabaseTests` |
| Each test seeds its own data | each test gets its **own database** on the shared container (`quotes_<guid>`) and seeds only what it needs |
| Works in GitHub Actions | `.github/workflows/day-3-7.yml` (ubuntu runner has Docker) |
| Catch SQL Server-specific bugs | `SqlServerBehaviourTests`: collation, transaction isolation, datetime precision, column lengths |

**32 tests, all against SQL Server.**

## 2. What changed in the API: SQLite → SQL Server

| File | Change |
|---|---|
| `QuotesApi.csproj` | `Microsoft.EntityFrameworkCore.Sqlite` → `Microsoft.EntityFrameworkCore.SqlServer` 11.0.0 |
| `Extensions/InfrastructureExtensions.cs` | `UseSqlite` → `UseSqlServer` |
| `Migrations/` | the SQLite migrations are replaced by one SQL Server migration, `InitialSqlServer` (`nvarchar(n)`, `datetime2`, `uniqueidentifier`, `bit`, `IDENTITY`) |
| `appsettings.json` | local default: SQL Server LocalDB (`(localdb)\MSSQLLocalDB`, database `QuotesApi`) |
| `Auth/RefreshTokenService.cs` | comment only: how concurrent rotation is serialised on SQL Server |

No retry-on-failure execution strategy: `RefreshTokenService` opens its own transaction, which
EF's retrying strategy doesn't allow.

## 3. How the tests use the container

```
SqlServerFixture (once per test run)        QuotesApiFactory (once per test)
  start SQL Server 2022 container      →      new database quotes_<guid> on that container
  ...all tests run...                         app starts → MigrateAsync() creates the schema
  dispose → container removed                 test seeds its own data, asserts, ends
```

- One container, not one per test: starting SQL Server takes ~10–20 s; a new database on a running
  server takes well under a second.
- Tests in the collection run one after another, each on its own database: no shared rows.
- `FakeClock` still replaces `IClock` (from piece 6); nothing else is replaced.

## 4. SQL Server behaviour the tests pin down

| Test | SQL Server behaviour | Why SQLite misses it |
|---|---|---|
| `Login_RefreshTokenTimestamps_RoundTripToTheTick` | `datetime2(7)` keeps 100 ns ticks | SQLite stores text; old `datetime` would round to 1/300 s |
| `UsersTable_EmailsDifferingOnlyInCase_AreRejectedByTheUniqueIndex` | default collation is case-insensitive | SQLite compares binary |
| `Login_EmailInDifferentCase_FindsTheSameUser` | app normalises emails, so lookups work either way | — |
| `QuotesTable_TextLongerThanColumn_IsRejectedByTheDatabase` | `nvarchar(1000)` is enforced (error 2628) | SQLite ignores lengths |
| `Refresh_SameTokenSentConcurrently_ExactlyOneSucceedsAndTheChainIsRevoked` | READ COMMITTED + row locks: exactly one rotation wins, the rest count as reuse, no deadlock | SQLite serialises all writers |

## 5. Run it

Needs **Docker running** (Docker Desktop on Windows/macOS).

```bash
dotnet test day-3/piece-7/tests/Quotes.Tests.Integration
```

First run pulls the image (~1.5 GB, a few minutes). Later runs reuse it: about 2 minutes for all
32 tests, most of it SQL Server starting up. In CI the image is pulled in its own step on every run
(GitHub runners start clean).

To run the API itself locally you need SQL Server LocalDB (installed with Visual Studio), or point
`ConnectionStrings:Quotes` at any SQL Server.

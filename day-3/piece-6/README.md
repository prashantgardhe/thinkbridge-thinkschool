# Day 3 · Piece 6 — Integration tests with WebApplicationFactory

The piece-5 Quotes API, unchanged, plus a new test project, `tests/Quotes.Tests.Integration`.
`WebApplicationFactory<Program>` boots the **real app in memory** with the full pipeline (routing,
authentication, authorization policies, middleware, endpoints, repositories, EF Core), without a
network or a real server.

## 1. The task and where each requirement is implemented

| Requirement | Where |
|---|---|
| `Quotes.Tests.Integration` using `WebApplicationFactory<TProgram>` | `tests/Quotes.Tests.Integration`, `Infrastructure/QuotesApiFactory.cs` |
| Override the DbContext with in-memory SQLite via `ConfigureWebHost` | `QuotesApiFactory.ConfigureWebHost`: removes the app's SQLite-file registration, registers `UseSqlite(<in-memory connection>)` |
| Override `IClock` with a fake | `QuotesApiFactory.ConfigureWebHost` → `Infrastructure/FakeClock.cs` |
| Anything else stays real | nothing else is replaced; Entra ID is switched off (local JWT only) |
| Every endpoint, success + failure | `QuoteEndpointsTests` (`/api/quotes`), `AuthEndpointsTests` (`/api/auth`) |
| Auth-required endpoints with and without tokens | POST / DELETE quotes, `GET /api/auth/me`: with token → 2xx, without → 401, wrong user → 403 |
| Validation returns ProblemDetails | status 400, `application/problem+json`, `errors` per field (paging, id, quote body, login, refresh) |
| EF migrations applied | `DatabaseTests`: all migrations applied, none pending, every table exists |
| Each test: own HttpClient + fresh DB, no shared state | every test starts with `await using var api = new QuotesApiFactory();` → own app, own client, own in-memory database, gone at the end of the test. `DatabaseTests.TwoTests_EachWithItsOwnFactory_DoNotSeeEachOthersData` proves it |

**27 integration tests.** No secrets needed: each factory generates its own JWT signing key.

## 2. How the factory works

```csharp
builder.ConfigureTestServices(services =>
{
    // Database: in-memory SQLite, one private database per factory (per test)
    services.RemoveAll<DbContextOptions<QuotesDbContext>>();
    services.RemoveAll<IDbContextOptionsConfiguration<QuotesDbContext>>();
    services.AddDbContext<QuotesDbContext>(options => options.UseSqlite(_connection));

    // Clock: a FakeClock tests can move
    services.RemoveAll<IClock>();
    services.AddSingleton<IClock>(Clock);
});
```

- **Database**: `DataSource=:memory:` lives as long as its connection is open. The factory opens it in
  its constructor and closes it on dispose, so each test's database is born and destroyed with the test.
  The app's own startup code (`Database.MigrateAsync()`) creates the schema, so the **real EF
  migrations** run in every test.
- **Clock**: `FakeClock` starts at the real current time and moves only when a test says so:
  - `api.Clock.Advance(TimeSpan.FromDays(8))` → the refresh token has expired → **401**.
  - `api.Clock.Advance(TimeSpan.FromHours(-2))` before login → the API mints an access token that is
    already expired → **401** `invalid_token`.

**Checked by mutation**: removing the clock override fails the 2 time-based tests; removing the
database override fails 7 tests (data leaks between tests, and the in-memory check fails).

## 3. Tests

| Class | Covers |
|---|---|
| `QuoteEndpointsTests` (12) | `GET /api/quotes` (200, 400 ProblemDetails), `GET /{id}` (200, 404, 400), `POST` (401, 201 + Location, 400 ProblemDetails), `DELETE` (204, 401, 403, 404) |
| `AuthEndpointsTests` (11) | login (200, 401 ProblemDetails, 400 ProblemDetails), refresh (200, expired via fake clock 401, reuse 401, empty 400), logout (204 then refresh 401), me (200, 401, expired token 401) |
| `DatabaseTests` (4) | migrations applied, tables exist, database is in memory, tests don't share data |

## 4. Run it

```bash
dotnet test day-3/piece-6/tests/Quotes.Tests.Integration
dotnet test day-3/piece-6/tests/Quotes.Tests.Integration --logger "console;verbosity=normal"   # every test name
```

CI: `.github/workflows/day-3-6.yml` (badge **Day-3 Piece-6 CI** in the root README).
Testcontainers (a real database in Docker) is the next piece.

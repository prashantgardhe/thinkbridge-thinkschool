# Day 2 · Piece 1 — Dependency injection lifetimes and `IClock`

**Exercise:** register one service of each DI lifetime (Transient, Scoped, Singleton), each for a
stated reason, and inject an `IClock` instead of reading the system time directly, so tests can fix
the clock.

Starting point: a copy of `day-1/day-1.3/QuotesApi` (before Collections).

> Full write-up, including the reasoning behind every choice: [REFACTOR_DAY2_NOTES.md](REFACTOR_DAY2_NOTES.md)

## What was done

| Lifetime | Service | Why this lifetime |
|---|---|---|
| Singleton | `IClock` → `SystemClock` | Holds no state, so one shared instance is safe on every thread. |
| Scoped | `QuotesDbContext`, `IQuoteRepository` | `DbContext` is not thread-safe and tracks entities per request. |
| Transient | `ICreateQuoteValidator` → `CreateQuoteValidator` | Stateless and cheap. |

- **`IClock` has a real job.** Quotes now have `CreatedAt`, set from `IClock.UtcNow` in `POST /api/quotes`,
  and returned by GET and POST. The migration `AddQuoteCreatedAt` adds the column.
- **Validation moved** out of the endpoint into `CreateQuoteValidator`. The rules and messages are unchanged.
- **Lifetime mistakes stop the app at startup.** `ValidateScopes` and `ValidateOnBuild` are on in every
  environment, so a Singleton that depends on a Scoped service (a "captive dependency") fails at startup
  instead of corrupting data under load.

## Key files

| Path | Purpose |
|---|---|
| `QuotesApi/Common/IClock.cs`, `SystemClock.cs` | The clock abstraction and its real implementation. |
| `QuotesApi/Extensions/InfrastructureExtensions.cs` | All three lifetimes are registered here, with comments. |
| `QuotesApi/Validation/` | `ICreateQuoteValidator` and `CreateQuoteValidator`. |
| `QuotesApi/Program.cs` | Lifetime validation; `public partial class Program` for tests. |
| `tests/QuotesApi.Tests/Fakes/FakeClock.cs` | A clock the tests control (`Set`, `Advance`). |

## Run it

```powershell
cd D:\thinkSchool\day-2\piece-1
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests --logger "console;verbosity=normal"
cd QuotesApi; dotnet run --launch-profile http        # http://localhost:5235
```

Migrations are applied automatically at startup.

## Tests: 14 passing

| File | Count | What it proves |
|---|---|---|
| `QuoteCreatedAtTests.cs` | 4 | `CreatedAt` equals the fixed clock exactly; `Advance(2h)` moves it by exactly 2 hours. |
| `ServiceLifetimeTests.cs` | 4 | Each lifetime behaves as registered; a captive dependency is rejected at build time. |
| `CreateQuoteValidatorTests.cs` | 6 | The validation rules, as plain unit tests. |

## Limitations

- Rows created before the migration get `CreatedAt = 0001-01-01`, because their real creation time was never recorded.
- SQLite cannot sort or filter `DateTimeOffset` columns in SQL. That would need a value converter.

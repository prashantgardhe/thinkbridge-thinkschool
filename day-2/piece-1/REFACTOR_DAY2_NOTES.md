# Refactoring Notes – Day 2 (Piece 1)

## Objective

Use dependency injection on purpose instead of by habit:

- Register one service of each lifetime (Transient, Scoped, Singleton) in the Quotes API, each for a stated reason.
- Add an `IClock` abstraction, registered as a Singleton, and inject it wherever the code needs the current time.
- Show why this is useful: tests can fix the clock.

Day 2 starts from an exact copy of `day-1/day-1.3/QuotesApi`, the version before Collections were added. The copied `bin/`, `obj/` and `quotes.db` were deleted first. They are build output and old data, and all of them are recreated automatically.

## 1. The Three Lifetimes

| Lifetime | One instance per… | Use it for | Danger if wrong |
|---|---|---|---|
| **Transient** | each time it is resolved | Stateless services, especially ones with internals that are not thread-safe | Small: costs a few extra allocations |
| **Scoped** | HTTP request | `DbContext` and repositories that use it | Resolving it outside a request, or holding it in a Singleton |
| **Singleton** | application lifetime | Stateless cross-cutting services: clock, caches, configuration | Any state it holds is shared by every request and every thread |

**The rule:** a service must never depend on a service with a *shorter* lifetime. A Singleton that receives a Scoped `DbContext` keeps the first request's `DbContext` forever. Every later request, on any thread, then shares one change tracker that is not thread-safe. This "captive dependency" fails silently: data goes stale, changes leak between requests, and errors appear only under concurrent load.

## 2. What Was Registered, and Why

All registrations are in `QuotesApi/Extensions/InfrastructureExtensions.cs`.

| Lifetime | Service | Reason |
|---|---|---|
| Singleton | `IClock` → `SystemClock` | No state at all. One shared instance is safe on every thread. |
| Scoped | `QuotesDbContext` (via `AddDbContext`) | Tracks entities and is not thread-safe, so each request needs its own. |
| Scoped | `IQuoteRepository` → `QuoteRepository` | Depends on `QuotesDbContext`, so it cannot live longer than it. |
| Transient | `ICreateQuoteValidator` → `CreateQuoteValidator` | Stateless and cheap; builds a new error dictionary on every call. |

All dependencies arrive through constructor injection or endpoint parameters. No class calls `new` on a service it depends on.

**Note on the Transient choice:** `CreateQuoteValidator` has no state, so a Singleton would also be safe. Transient was chosen because it is the simplest correct lifetime for a stateless service and it gives the exercise a real Transient registration. A Transient service may depend on Scoped or Singleton services, which leaves room for the validator to grow, for example by checking for duplicate quotes through the repository.

## 3. `IClock`

```csharp
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
```

The Day 1.3 code never read the current time, so there was no `DateTime.UtcNow` to replace. To give the clock a real job, quotes now record when they were created:

- `Quote.CreatedAt` (`DateTimeOffset`) was added and marked required in `QuotesDbContext`.
- `QuoteResponse` now includes `CreatedAt`, so `GET` and `POST` both return it.
- The POST endpoint receives `IClock` and sets `CreatedAt = clock.UtcNow`.
- The migration `20261208055952_AddQuoteCreatedAt` adds the column. The tool generated the class name `_20261208055952_AddQuoteCreatedAt`, which was renamed to `AddQuoteCreatedAt`.

`DateTimeOffset` was used instead of `DateTime` because it keeps the UTC offset, so the value cannot be mistaken for local time.

**Why this matters:** with `DateTimeOffset.UtcNow` written inside the endpoint, a test can only check that `CreatedAt` is "roughly now". With `IClock` injected, a test registers a `FakeClock` and checks for the exact value.

## 4. Other Changes

### Validation moved out of the endpoint

The private static `Validate()` method in `QuoteEndpointExtensions.cs` became `CreateQuoteValidator`, behind `ICreateQuoteValidator`. The rules and error messages did not change. The length limits are now the constants `AuthorMaxLength` (100) and `TextMaxLength` (1000).

### Response mapping

`new QuoteResponse(q.Id, q.Author, q.Text)` appeared three times in the endpoints. It is now one `ToResponse(Quote)` helper, so adding `CreatedAt` changed one line instead of three.

### Lifetime checks at startup (`Program.cs`)

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
```

ASP.NET Core turns these on only in the Development environment. Here they are on everywhere, so a captive dependency stops the app at startup instead of corrupting data in production.

- `ValidateOnBuild` checks every registration when the app starts, including Singleton → Scoped dependencies.
- `ValidateScopes` rejects resolving a Scoped service from the root provider at runtime.

`public partial class Program { }` was also added at the end of `Program.cs`, so the test project can host the API with `WebApplicationFactory<Program>`.

## 5. Tests

New project: `tests/QuotesApi.Tests` (xUnit, `Microsoft.AspNetCore.Mvc.Testing` 11.0.0, `net11.0`).

| File | Tests | What it proves |
|---|---|---|
| `Fakes/FakeClock.cs` | — | A clock the test controls, with `Set()` and `Advance()`. |
| `Infrastructure/QuotesApiFactory.cs` | — | Hosts the real API in memory. It swaps only the clock (fixed at `2026-01-15 09:30 UTC`) and the database (a temporary SQLite file, deleted when the test ends). |
| `QuoteCreatedAtTests.cs` | 4 | `CreatedAt` equals the fixed time exactly. It is unchanged after saving and reading back. After `Advance(2h)`, the next quote is exactly 2 hours later. An invalid request saves nothing. |
| `ServiceLifetimeTests.cs` | 4 | Uses the real `AddInfrastructure`. The clock is the same instance across scopes. The repository and `DbContext` are the same within a scope and different across scopes. The validator is new on every resolve. A Singleton that depends on `IQuoteRepository` is rejected by `ValidateOnBuild`. |
| `CreateQuoteValidatorTests.cs` | 6 | The validation rules, as plain unit tests with no container. |

Run them with:

```
dotnet test day-2/piece-1/tests/QuotesApi.Tests
```

## 6. Verification

- `dotnet build`: 0 warnings, 0 errors.
- `dotnet test`: 14 passed, 0 failed.
- **The clock tests can fail.** `clock.UtcNow` was temporarily replaced with `DateTimeOffset.UtcNow` in the endpoint. The 3 `CreatedAt` tests failed. After the change was undone, all 14 passed again.
- **Manual run:** on a fresh database, both migrations were applied at startup. `POST /api/quotes` returned `201` with `createdAt`. An empty request returned `400` with the same errors as Day 1.3. `GET /api/quotes` included `createdAt`.

## 7. Known Limitations

- **Rows created before this migration** get `CreatedAt = 0001-01-01T00:00:00+00:00`, the default the migration fills in. Their real creation time was never recorded. This piece started from an empty database, so no rows were affected.
- **SQLite stores `DateTimeOffset` as text.** The EF Core SQLite provider cannot translate `ORDER BY` or range comparisons on `DateTimeOffset` columns into SQL. Sorting or filtering quotes by `CreatedAt` later would need a value converter, for example storing UTC ticks as `long`.
- **Framework code still uses the system time.** Log timestamps and EF internals use the system time, not `IClock`. Only application code uses the abstraction, which is what the exercise asks for.

## 8. Files Changed

**API: `QuotesApi/`**

| File | Change |
|---|---|
| `Common/IClock.cs` | New |
| `Common/SystemClock.cs` | New |
| `Validation/ICreateQuoteValidator.cs` | New |
| `Validation/CreateQuoteValidator.cs` | New (moved from the endpoint file) |
| `Domain/Quote.cs` | Added `CreatedAt` |
| `Contracts/QuoteResponse.cs` | Added `CreatedAt` |
| `Infrastructure/QuotesDbContext.cs` | `CreatedAt` marked required |
| `Extensions/InfrastructureExtensions.cs` | Singleton, Scoped and Transient registrations, with comments |
| `Extensions/QuoteEndpointExtensions.cs` | Injects `IClock` and the validator; `ToResponse` helper |
| `Migrations/20261208055952_AddQuoteCreatedAt.cs` and `.Designer.cs` | New migration |
| `Migrations/QuotesDbContextModelSnapshot.cs` | Updated by EF tooling |
| `Program.cs` | Lifetime validation on; `public partial class Program { }` |

**Tests: `tests/QuotesApi.Tests/`:** all files are new (see section 5).

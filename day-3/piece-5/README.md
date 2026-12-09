# Day 3 · Piece 5 — Unit tests with xUnit, FluentAssertions and NSubstitute

Built on Piece 3. Adds a separate unit test project, `tests/Quotes.Tests.Unit`, next to the existing
integration tests (`tests/QuotesApi.Tests`), plus the small production changes that make the code
unit-testable: an `IClock`, and the reuse-detection rule moved into the domain.

## 1. The task and where each requirement is implemented

| Requirement | Where |
|---|---|
| `Quotes.Tests.Unit` with xUnit + FluentAssertions + NSubstitute | `tests/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj` |
| One test class per production class | `Domain/QuoteTests` → `Quote`, `Domain/RefreshTokenTests` → `RefreshToken`, `Auth/JwtOptionsTests`, `Auth/EntraIdOptionsTests`, `Auth/JwtTokenServiceTests`, `Auth/RefreshTokenServiceTests`, `Auth/QuoteOwnerHandlerTests` |
| Naming `Method_StateUnderTest_ExpectedBehavior` | every test, e.g. `Create_AuthorLongerThanMax_ReturnsAuthorTooLongError` |
| Validators, every branch | `JwtOptionsTests` (`JwtOptions.LoadAndValidate`), `EntraIdOptionsTests` (`EntraIdOptions.LoadAndValidate`) |
| `Quote.Create`: success + every failure mode | `QuoteTests` |
| Refresh-token reuse detection | `RefreshTokenTests` (the rule, pure) and `RefreshTokenServiceTests` (the rule applied: whole family revoked, warning logged) |
| `IClock`-using services with a fake clock | `JwtTokenServiceTests`, `RefreshTokenServiceTests`, using `Fakes/FakeClock` |
| AAA, FluentAssertions, no hidden setup, `[Theory]` + `[InlineData]` | every test has `// Arrange // Act // Assert`; no constructors or shared fixtures; parameterized cases use `[InlineData]` |

**45 test methods, 70 test cases.** Run: `dotnet test tests/Quotes.Tests.Unit`.

## 2. Production changes (small, behaviour unchanged)

### `IClock`

```csharp
public interface IClock { DateTime UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }
```

Registered as a singleton (`AuthenticationExtensions`). `JwtTokenService` (token `iat`/`exp`) and
`RefreshTokenService` (issue, rotate, revoke) take it in their constructors instead of reading
`DateTime.UtcNow`. In tests, `FakeClock` stands still until the test calls `Advance(...)`, so
"8 days later the refresh token is expired" takes no time and never flakes.

The JWT middleware's own expiry check still uses real time. That's correct: it validates real requests.

### Reuse detection as a domain rule

`RefreshToken.CheckUsable(now)` returns `Usable`, `Reused`, `Revoked` or `Expired`.
`RefreshTokenService.RotateAsync` switches on it instead of making the same checks inline. Reuse is
checked first: a rotated token presented again is a leak even if it has since expired.

All 112 integration tests still pass unchanged.

## 3. Choices worth knowing

- **FluentAssertions 7.2.2, not 8.x.** Version 8 needs a paid licence for commercial use; 7.x is
  Apache 2.0 with the same `.Should()` API.
- **NSubstitute** mocks `IQuoteRepository` in `QuoteOwnerHandlerTests`, which needs no database at all.
- **`RefreshTokenServiceTests` uses in-memory SQLite, not a mock.** The service depends on transactions
  and `ExecuteUpdateAsync`; a mock would only test the mock. Each test gets its own private database.
  Each service call also gets a fresh `DbContext` (`AsRequest`), like one HTTP request in the API.
  With a shared context, EF's change tracker serves stale rows and the reuse test passed for the
  wrong reason, so this is deliberate.
- **Logger**: `Fakes/ListLogger<T>` records log calls. NSubstitute's `Received()` is brittle on
  `ILogger.Log<TState>` because the state type is internal.
- **Checked by mutation**: swapping the order in `CheckUsable` (revoked before reused) fails
  4 tests, in both `RefreshTokenTests` and `RefreshTokenServiceTests`.
- The old pure-unit files in the integration project (`Domain/QuoteTests.cs`, `JwtOptionsTests.cs`)
  moved here, rewritten with FluentAssertions, so each test has one home.

## 4. CI

`.github/workflows/day-3-5.yml` builds both projects, then runs a **Unit tests** step and an
**Integration tests** step. Test results are uploaded as `.trx` artifacts.

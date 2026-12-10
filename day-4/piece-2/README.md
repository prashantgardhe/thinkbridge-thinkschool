# Day 4 · Piece 2 — Auth code to 80%+ coverage

Goal: the Day 3 auth code reaches **80%+ line coverage**. Every uncovered line or branch either
gets a test that would catch a real regression, or is deleted because it is dead.

The code starts as a copy of Day 4 Piece 1 (same API, .NET 10, SQL Server 2022 through Testcontainers).
Day 4 Piece 1 itself is unchanged.

## Result

Measured locally on 2026-12-10. Both test projects were run, and ReportGenerator merged their coverage.

| Scope | Line coverage before | Line coverage after | Branch coverage before | Branch coverage after |
|---|---|---|---|---|
| **Auth code** (`QuotesApi/Auth/`, namespace `QuotesApi.Auth`) | **73.3%** (206 / 281) | **99.6%** (314 / 315) | ~49% | **96.2%** (102 / 106) |
| Whole `QuotesApi` (migrations excluded) | 85.1% (628 / 738) | 95.3% (764 / 801) | 52.5% | 89.0% (130 / 146) |

- Tests: **110**, all passing. That is 73 unit tests (new) and 37 integration tests (32 existing + 5 new).
- The one auth line still uncovered is `SystemClock.UtcNow => DateTime.UtcNow`. Every test replaces the clock
  with a fake one, and a test that only checks `DateTime.UtcNow` returns `DateTime.UtcNow` would catch nothing.

## What was found, and what was done

### Dead code, deleted

| Code | Why it was dead |
|---|---|
| `RefreshToken.Revoke(...)` | Never called. Rotation and logout revoke tokens with conditional SQL `UPDATE`s (`ExecuteUpdateAsync`) in `RefreshTokenService`. Those `UPDATE`s are what make concurrent rotation safe. |
| `RefreshToken.IsActive(...)` | Never called. `IsSessionActiveAsync` asks the database directly. |
| `JwtTokenService.CreateAccessToken(user, issuedAtUtc, sessionId?)` overload and the optional `sessionId` | Production always passes a session, and no test used the overload. The `if (sessionId is not null)` branch could never be false. |
| Second user lookup in `RefreshTokenService.RotateAsync` (`if (user is null) return null`) | `RefreshTokens.UserId` is a foreign key with cascade delete, so a stored token always has its user. The token and its user are now loaded in **one** query (a join), which also saves a database round-trip. |

### Design problem found: a security gap, now fixed

`RejectIfSessionRevokedAsync` **accepted** a correctly signed local token that had **no `sid` claim**, and
skipped the session check. Such a token can never be revoked: logout would not stop it before it expires.
The code assumed "the API always adds sid", but nothing enforced it, because `sessionId` was optional.

Fix:
- `sessionId` is now required when minting a token.
- A local token without a valid `sid` gets 401 (fail closed).
- The integration test `Me_ValidlySignedLocalTokenWithoutSessionId_Returns401` pins this behaviour.

### Untested behaviour, now tested

**New unit-test project: `tests/Quotes.Tests.Unit`.** It needs no Docker and runs in about 1 second.

| Test class | What regression it would catch |
|---|---|
| `JwtOptionsTests` | The API starting with no signing key, a non-Base64 key, a key shorter than 256 bits, a missing issuer or audience, or out-of-range token lifetimes. Admin matching that is too loose (`admin@example.com.evil.test`). |
| `EntraIdOptionsTests` | Entra configured with `common`, `organizations` or a domain name, any of which would accept tokens from *any* tenant. A non-GUID client ID or a non-https instance. The wrong issuers or audiences being trusted. |
| `AuthSchemesTests` | A token from another tenant, or a malformed header, being routed to the Entra validator. Only this tenant's v1/v2 issuers may select it. |
| `AuthenticationRegistrationTests` | Someone weakening token validation: issuer, audience, signing-key or lifetime checks turned off, `ClockSkew` back to 5 minutes, `alg` not pinned (HS256 local / RS256 Entra), or the session check removed. Also checks the Entra scheme exists only when configured. |
| `CallerIdentityTests` | A local user and an Entra user getting the same owner ID (`local:7` vs `entra:7`). A caller with no `sub`/`oid`, or not authenticated, getting an owner ID. |
| `ScopeClaimsTests` | `"openid quotes.write"` not being split, which would make every write a 403. Entra's `scp` not being recognised. Duplicates. |
| `JwtTokenServiceTests` | Tokens missing `sid` or `scope`, the wrong lifetime, non-admins getting the moderator role, refresh tokens that are not random. |
| `QuoteDeleteHandlersTests` | The owner handler *allowing* a delete when it has no route id or no HTTP context, when it must deny. The moderator handler accepting the wrong claim type. |
| `DevelopmentUserSeederTests` | Seeding not being idempotent on restart, or storing the plain-text password. |

**New integration tests (real API + SQL Server):**

| Test | Behaviour |
|---|---|
| `DeleteQuote_ModeratorDeletesSomeoneElsesQuote_Returns204AndQuoteIsGone` | The moderator path of the delete policy had **no test at all** before. |
| `Logout_AccessTokenOfThatSession_StopsWorkingBeforeItExpires` | Logout ends the session immediately, not just at token expiry. |
| `Me_ValidlySignedLocalTokenWithoutSessionId_Returns401` | The fix above. |
| `Refresh_UnknownToken_Returns401` | A random refresh token is rejected. |
| `Logout_UnknownToken_Returns204AndOtherSessionsKeepWorking` | Logout does not reveal whether a token exists, and does not touch other sessions. |

**Checked by breaking the code on purpose:**
- Putting back the "no sid → accept" bypass fails `Me_ValidlySignedLocalTokenWithoutSessionId_Returns401`.
- Removing the moderator rule fails the moderator integration test and a unit test.

## CI

Workflow [`.github/workflows/day-4-2.yml`](../../.github/workflows/day-4-2.yml), name `Day-4 Piece-2 CI`,
job `Build, test & auth coverage`. It is separate from Piece 1's `ci.yml`, which keeps testing `day-4/piece-1` only.

- **Runs on:** pushes to `main` or `day-4/**` and PRs into `main` that touch `day-4/piece-2/` or the workflow, plus a manual run.
- **Steps:**
  1. restore and build both test projects
  2. unit tests
  3. integration tests (SQL Server 2022 in Docker)
  4. merge both coverage files with ReportGenerator
- **Fails when:**
  - any test fails;
  - **auth line coverage** (namespace `QuotesApi.Auth`) is below **80%**;
  - there is not a coverage file from each of the two test projects.
- **Artifacts:**
  - `day-4-2-test-results`: both `.trx` files
  - `day-4-2-coverage`: Cobertura XML, plus HTML reports for the whole API and for auth only
- **Run summary page:** shows the auth table (the gate) and the whole-API table (for information).

To change the bar, edit `MIN_AUTH_LINE_COVERAGE` in the workflow.

## Run it

Needs the .NET 10 SDK, plus Docker running for the integration tests.

```bash
cd day-4/piece-2

dotnet test tests/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj \
  --collect:"XPlat Code Coverage" --settings coverlet.runsettings --results-directory TestResults
dotnet test tests/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj \
  --collect:"XPlat Code Coverage" --settings coverlet.runsettings --results-directory TestResults

# one-time: dotnet tool install --global dotnet-reportgenerator-globaltool --version 5.6.3
reportgenerator "-reports:TestResults/*/coverage.cobertura.xml" "-targetdir:CoverageReport" \
  "-reporttypes:Html;JsonSummary" "-assemblyfilters:+QuotesApi"                         # whole API
reportgenerator "-reports:TestResults/*/coverage.cobertura.xml" "-targetdir:CoverageReport/auth" \
  "-reporttypes:Html;JsonSummary" "-assemblyfilters:+QuotesApi" "-classfilters:+QuotesApi.Auth.*"  # auth only
```

Open `CoverageReport/auth/index.html` for the auth report. `TestResults/` and `CoverageReport/` are git-ignored.

## Where things are

| What | Where |
|---|---|
| API | `QuotesApi/` |
| Unit tests (new) | `tests/Quotes.Tests.Unit/Auth/` (xUnit, FluentAssertions 7, NSubstitute) |
| Integration tests | `tests/Quotes.Tests.Integration/` (WebApplicationFactory + Testcontainers SQL Server) |
| Coverage settings | `coverlet.runsettings` (QuotesApi only, migrations excluded) |

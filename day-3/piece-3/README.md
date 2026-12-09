# Day 3 · Piece 3 — Lock down the API end to end

Built on Piece 1 (local JWT + Entra ID) and Piece 2 (authorization policies). This piece wraps
Day 3 up: secure-by-default authorization, a guard test that keeps it that way, one acceptance
suite for the Day 3 checklist, and CI that runs it on every PR.

## 1. The Day 3 checklist and where each item lives

| Requirement | Where |
|---|---|
| Self-issued JWT for internal callers + Entra JWT for SPA users (dual scheme) | `Auth/AuthenticationExtensions.cs`, `Auth/AuthSchemes.cs`: a policy scheme picks `LocalJwt` or `EntraId` from the token's `iss`; the chosen scheme fully validates it |
| Refresh-token rotation with reuse detection | `Auth/RefreshTokenService.cs`: rotate within a token family; a replayed (already rotated) token revokes the whole family and logs a `SECURITY` warning (event 4001). Access tokens from a revoked family are rejected too (see below) |
| Policies on every mutating endpoint | `Program.cs` (policies + **fallback policy**), `Extensions/*EndpointExtensions.cs`. Enforced by `EndpointAuthorizationCoverageTests` |
| Integration tests for the five scenarios | `tests/QuotesApi.Tests/Day3AuthAcceptanceTests.cs` (test names start `S1`…`S5`) |
| CI runs the integration tests | `.github/workflows/day-3-3.yml` |

## 2. What changed in this piece

### Deny by default

```csharp
options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
```

Before, an endpoint was public unless it asked for a policy. Now it requires a signed-in caller
unless it says `.AllowAnonymous()`. The public endpoints say so explicitly:

| Endpoint | Authorization |
|---|---|
| `GET /api/quotes`, `GET /api/quotes/{id}` | `AllowAnonymous` (quotes are public to read) |
| `POST /api/auth/login`, `/refresh`, `/logout` | `AllowAnonymous` (they *issue or end* tokens, so can't require one; they check credentials / the refresh token instead) |
| `GET /api/auth/me` | authenticated |
| `POST /api/quotes` | `can-edit-quotes` |
| `DELETE /api/quotes/{id}` | `can-delete-quote` |

### Revoking a session kills its access tokens immediately

Each local access token carries `sid` = its refresh-token family (the session). When a local token is
validated, `AuthenticationExtensions.RejectIfSessionRevokedAsync` checks that the family still has an
unrevoked refresh token (one indexed lookup). After **logout** or **reuse detection** the answer is no,
so every access token from that session gets **401** at once, not 15 minutes later. Other sessions of
the same user are unaffected. Entra tokens are not checked here: Entra owns those sessions.

### A test that keeps every mutating endpoint behind a policy

`EndpointAuthorizationCoverageTests` reads the **real route table** (`EndpointDataSource`), not a
hand-kept list, and fails if:

- a `POST`/`PUT`/`PATCH`/`DELETE` endpoint has no named policy (other than the three token endpoints),
- any mutating endpoint other than login/refresh/logout is anonymous,
- any endpoint makes no explicit choice (`AllowAnonymous` or `RequireAuthorization`),
- an endpoint names a policy that isn't registered, or the fallback policy is gone.

Checked by mutation: replacing `.RequireAuthorization(Policies.CanEditQuotes)` on `POST /api/quotes`
with `.AllowAnonymous()` fails 3 coverage tests and the S1 tests.

## 3. The acceptance suite

Every scenario runs through the real pipeline (in-memory server, real SQLite file, production DI,
auth and migrations), against **both** token kinds and **both** mutating quote endpoints where it applies.

| # | Scenario | Expected | Cases |
|---|---|---|---|
| S1 | Anonymous | **401** + `WWW-Authenticate: Bearer`; nothing changes | POST, DELETE; malformed headers (`Bearer`, `Bearer not-a-jwt`, `Basic …`) |
| S2 | Authenticated, wrong policy | **403**; quote kept | Entra token without `quotes.write` (POST, DELETE own quote); deleting someone else's quote (local, Entra) |
| S3 | Authenticated, right policy | **201** create / **204** delete | local × Entra × POST/DELETE; moderators (local, Entra) delete anyone's quote; `/me` reports the right scheme |
| S4 | Expired token | **401** `invalid_token` | local × Entra × POST/DELETE; local token 1 s past expiry (no clock skew) |
| S5 | Revoked refresh chain | **401** | reuse revokes every token in the chain, including the legitimate newest one; the chain's unexpired **access tokens** are rejected too; logout does the same for its session only; revocation persisted; a fresh login still works |

"200" in the brief is read as "success": the API returns the precise codes, 201 Created and 204 No Content.

## 4. Run it

```bash
cd day-3/piece-3/tests/QuotesApi.Tests
dotnet test                                                     # everything (139 tests)
dotnet test --filter "FullyQualifiedName~Day3AuthAcceptanceTests" # just the checklist
```

No secrets are needed: the test host generates a fresh HS256 key per run and signs "Entra" tokens
with a test RSA key for a made-up tenant (no call to login.microsoftonline.com).

CI (`day-3-3.yml`) runs on pushes to `day-3/**` branches and PRs to `main` touching `day-3/piece-3/**`: build (Release), then an
**Auth integration tests** step (the auth-related classes, 106 tests), then the full suite.
`.trx` results are uploaded as an artifact.

## 5. Known limits (deliberate, worth a reviewer's eye)

- **Local access tokens are no longer purely stateless**: each request with one costs one indexed
  database lookup (the session check above). That's the price of instant revocation.
- **Entra tokens get the default 5-minute clock skew**; local tokens get zero. The S4 Entra case uses a
  token expired 30 minutes ago.
- The fallback policy also applies to unknown URLs: an anonymous request to a route that doesn't
  exist gets 401, not 404. It's intentional: it doesn't reveal which routes exist.

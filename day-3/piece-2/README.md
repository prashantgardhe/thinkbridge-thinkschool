# Day 3 · Piece 2 — Authorization policies and claims

Built on Day 3 Piece 1 (local JWT + Entra ID). Piece 1 answered **who** is calling (authentication).
Piece 2 answers **can they** do this (authorization):

| Answer | Meaning | When |
|---|---|---|
| **401 Unauthorized** | We don't know who you are | No token, or an invalid or expired token |
| **403 Forbidden** | We know who you are, but you may not do this | Missing `quotes.write`, or deleting someone else's quote |

## 1. The task and where each requirement is implemented

| # | Requirement | Where |
|---|---|---|
| 1 | Keep authentication and authorization separate | Authentication: `Auth/AuthenticationExtensions.cs` (unchanged design). Authorization: `AddAuthorization` in `Program.cs` |
| 2 | Use policies, not roles directly | Endpoints only name policies (`Auth/Policies.cs`). The single role, `Quotes.Admin`, is read only inside `QuoteModeratorHandler` |
| 3 | Define policies in `Program.cs` with `RequireClaim("scope", "quotes.write")` | `Program.cs`: `can-edit-quotes` and `can-delete-quote` |
| 4 | Apply them with `.RequireAuthorization("can-edit-quotes")` | `Extensions/QuoteEndpointExtensions.cs`: POST → `can-edit-quotes`, DELETE → `can-delete-quote` |
| 5 | Custom requirement: `IAuthorizationRequirement` + `AuthorizationHandler<T>` for "delete your own quotes, not others'" | `Auth/QuoteOwnerRequirement.cs`, `Auth/QuoteOwnerHandler.cs` |
| 6 | Inject services into the handler (resolved from DI) | `QuoteOwnerHandler(IQuoteRepository quotes, CallerIdentity callers)`, registered with `AddScoped<IAuthorizationHandler, ...>` in `Program.cs` |

## 2. The rules

```
POST   /api/quotes        can-edit-quotes  = authenticated AND scope quotes.write
DELETE /api/quotes/{id}   can-delete-quote = authenticated AND scope quotes.write
                                             AND QuoteOwnerRequirement:
                                                 QuoteOwnerHandler     → caller created the quote
                                              OR QuoteModeratorHandler → caller has role Quotes.Admin
GET    /api/quotes...     public (unchanged)
```

- A policy's requirements must **all** pass (AND). A requirement with several handlers passes if **any**
  handler succeeds (OR). That gives "owner **or** moderator".
- If the quote doesn't exist, the owner handler lets the request through, so the endpoint answers **404**
  rather than 403. Quotes are publicly readable, so this reveals nothing.

| Situation | Result |
|---|---|
| No or invalid token | 401 |
| Token without `quotes.write` (POST or DELETE) | 403 |
| Create a quote | 201; the quote stores you as its owner |
| Delete your own quote | 204 |
| Delete someone else's quote | 403 (the quote is kept) |
| Moderator (`Quotes.Admin`) deletes any quote | 204 |
| Delete a quote created before Piece 2 (no owner) | 403 for users, 204 for moderators |
| Delete a missing quote | 404 |
| Entra token with `quotes.write` but no user (`oid`), such as app-only | 403 on POST: a quote needs an owner |

## 3. Claims: where scopes, roles and owners come from

| | Local token (`/api/auth/login`) | Entra token |
|---|---|---|
| Scopes | `"scope": "quotes.write"`, added to every local token by `JwtTokenService` | `"scp": "access_as_user quotes.write"`, scopes granted in the app registration |
| Moderator role | `"roles": "Quotes.Admin"` if the email is in `Jwt:AdminEmails` | `"roles": ["Quotes.Admin"]` if the app role is assigned to the user |
| Owner ID (`CallerIdentity`) | `local:{sub}` (Users.Id) | `entra:{oid}` (the user's object ID in the tenant) |

- **`ScopeClaims`** runs after each token is validated (`OnTokenValidated`, both schemes). It splits the
  space-separated `scope` / `scp` value into **one `scope` claim per scope**. That's what lets
  `RequireClaim("scope", "quotes.write")` work for both token types: `RequireClaim` compares whole values,
  and Entra uses `scp`, not `scope`. Matching is exact: `quotes.write.extra` doesn't count.
- **Owner IDs carry a prefix**, so local user `7` and an Entra user can never be mistaken for each other.
- **Entra `oid`, not `sub`:** `oid` is the same in v1.0 and v2.0 tokens and across apps, while Entra's `sub`
  differs per app. A quote created with a v2.0 token can be deleted with the same user's v1.0 token (tested).
- **Why the moderator is a role, not a scope:** a scope is something a *user consents to give an app*, so any
  user could ask for an "admin" scope. A role is *assigned to a user by an administrator*. The policy hides
  this choice from the endpoints.

## 4. Files added and changed (compared with Piece 1)

| File | Status | What |
|---|---|---|
| `QuotesApi/Auth/Policies.cs` | **New** | Policy names, scope and role values |
| `QuotesApi/Auth/ScopeClaims.cs` | **New** | Splits `scope`/`scp` into one `scope` claim each |
| `QuotesApi/Auth/CallerIdentity.cs` | **New** | `local:{sub}` / `entra:{oid}` owner IDs |
| `QuotesApi/Auth/QuoteOwnerRequirement.cs` | **New** | The custom requirement |
| `QuotesApi/Auth/QuoteOwnerHandler.cs` | **New** | Owner check; gets `IQuoteRepository` from DI |
| `QuotesApi/Auth/QuoteModeratorHandler.cs` | **New** | `Quotes.Admin` may delete any quote |
| `QuotesApi/Program.cs` | Changed | `AddAuthorization` with both policies; handlers registered |
| `QuotesApi/Auth/AuthenticationExtensions.cs` | Changed | `OnTokenValidated = ScopeClaims.ExpandAsync` on both schemes; registers `CallerIdentity`; `AddAuthorization` moved to `Program.cs` |
| `QuotesApi/Auth/JwtOptions.cs` | Changed | `AdminEmails` setting |
| `QuotesApi/Auth/JwtTokenService.cs` | Changed | Local tokens carry `scope` and, for admins, `roles` |
| `QuotesApi/Domain/Quote.cs` | Changed | `OwnerId`, `IsOwnedBy`; `Create(author, text, ownerId)` requires an owner |
| `QuotesApi/Infrastructure/QuotesDbContext.cs` | Changed | `OwnerId` column (max 100, nullable for older rows) |
| `QuotesApi/Migrations/20261209083734_AddQuoteOwner.*` | **New** | Adds `Quotes.OwnerId` (existing rows get NULL) |
| `QuotesApi/Extensions/QuoteEndpointExtensions.cs` | Changed | Policies on POST/DELETE; owner saved on create; 403 documented |
| `QuotesApi/Extensions/AuthEndpointExtensions.cs`, `Contracts/MeResponse.cs` | Changed | `/me` also returns `ownerId`, `scopes`, `roles` |
| `QuotesApi/appsettings.json` | Changed | `Jwt:AdminEmails: []` |
| `tests/QuotesApi.Tests/**` | Copied from Piece 1 and updated | See section 7 |

## 5. Azure portal changes (for real Entra tokens)

Piece 1 created the `access_as_user` scope. Piece 2 needs `quotes.write`:

1. **App registrations → QuotesApi → Expose an API → + Add a scope**: name `quotes.write`,
   *Admins and users* can consent → **Add scope**.
2. Same page, **Authorized client applications** → the Azure CLI entry (`04b07795-8ddb-461a-bbee-02f9e1bf7b46`)
   → also tick `quotes.write`.
3. *(Optional, for an Entra moderator)* **App roles → + Create app role**: display name `Quotes Admin`,
   allowed member types *Users/Groups*, value **`Quotes.Admin`** → **Apply**. Then go to **Enterprise applications →
   QuotesApi → Users and groups → + Add user/group**, pick the user and the role → **Assign**.
4. *(For the SPA, later)* QuotesSpa → **API permissions** → add `quotes.write` → **Grant admin consent**.

Without step 1-2, an Entra token only has `access_as_user`: `GET` works, `POST`/`DELETE` return **403**. That's the
policy working as intended.

## 6. Configure and run

User Secrets are shared with Piece 1 (same `UserSecretsId`), so `Jwt:SigningKey`, `SeedUser:*` and `EntraId:*`
already work. To make a local user a moderator:

```powershell
cd day-3\piece-2\QuotesApi
dotnet user-secrets set "Jwt:AdminEmails:0" "dev@quotes.local"
dotnet run          # http://localhost:5235; the AddQuoteOwner migration is applied at startup
```

Log in again after changing `AdminEmails`: roles are written into the token when it's issued.

```powershell
# Entra: sign in again so the new scope is in the token
az account clear
az login --tenant <directory-tenant-id> --allow-no-subscriptions
$entra = az account get-access-token --resource api://<application-client-id> --query accessToken -o tsv

curl.exe -H "Authorization: Bearer $entra" http://localhost:5235/api/auth/me
# → "scopes": ["access_as_user", "quotes.write"], "ownerId": "entra:<your oid>", "roles": []

# Create (201), then delete your own quote (204)
$q = curl.exe -s -X POST -H "Authorization: Bearer $entra" -H "Content-Type: application/json" `
  -d '{\"author\":\"Seneca\",\"text\":\"Difficulties strengthen the mind, as labor does the body.\"}' `
  http://localhost:5235/api/quotes | ConvertFrom-Json
curl.exe -i -X DELETE -H "Authorization: Bearer $entra" http://localhost:5235/api/quotes/$($q.id)

# Someone else's (or an old, ownerless) quote → 403
curl.exe -i -X DELETE -H "Authorization: Bearer $entra" http://localhost:5235/api/quotes/1
```

## 7. Tests

```powershell
cd day-3\piece-2
dotnet test tests\QuotesApi.Tests
```

**104 tests pass.** They cover:
- **78 tests from Piece 1**, updated where Piece 2 changed the rules: `Quote.Create` now needs an owner, and the
  "delete with a valid token" test deletes the user's *own* quote. The Piece 1 known issue is also fixed here:
  `EntraIdApiFactory` now sets `EntraId:Audience`, so the real value in `appsettings.json` no longer breaks the v1 test.
- **New domain tests (5):** owner required, owner length, `IsOwnedBy` is exact.
- **New `AuthorizationPolicyTests` (21):**
  - claims for each token type
  - 403 without `quotes.write` (also with no scopes, or look-alike scopes)
  - 401 vs 403
  - own quote 204
  - another user's quote 403 (local, Entra, across providers)
  - delete with own quote but read-only token 403
  - v1/v2 token of the same Entra user
  - local and Entra moderators
  - ownerless quotes
  - 404 for missing quotes
  - `ScopeClaims` splitting

The ownership tests were checked by removing `QuoteOwnerRequirement` from the policy: the four
"someone else's quote" tests then fail.

**Why this piece has a tests folder:** the task doesn't ask for tests, but these rules are security rules.
"User B can't delete user A's quote" or "a token without `quotes.write` gets 403" can't be checked by hand
without several real accounts and hand-made tokens. Piece 2 also deliberately changes behaviour that the
copied Piece 1 tests relied on.

# Day 3 · Piece 1 — Entra ID as the identity provider (alongside the API's own JWT)

Built on Day 2 Piece 7 (JWT login + refresh token rotation). The Quotes API now accepts **two kinds of
bearer token** on every protected endpoint:

| Caller | Token comes from | Signed with | Scheme |
|---|---|---|---|
| Internal callers (scripts, other services) | `POST /api/auth/login` on this API (Day 2) | HS256, the API's own key | `LocalJwt` |
| SPA users (customers) | Microsoft Entra ID (Azure AD) sign-in | RS256, Microsoft's keys | `EntraId` |

**Why:** self-hosted JWT means the API stores and checks passwords. For customer-facing use, Entra ID does
the sign-in (password rules, MFA, lockout, resets), and the API only verifies the token Microsoft issued.
The API never sees the user's password and needs no client secret.

## Contents

1. [The task and where each requirement is implemented](#1-the-task-and-where-each-requirement-is-implemented)
2. [How it works](#2-how-it-works)
3. [Files added and changed](#3-files-added-and-changed)
4. [Endpoints](#4-endpoints)
5. [Set up Entra ID (Azure portal)](#5-set-up-entra-id-azure-portal)
6. [Configure the API](#6-configure-the-api)
7. [Run and test with a real Entra token](#7-run-and-test-with-a-real-entra-token)
8. [Automated tests](#8-automated-tests)
9. [Scopes (`access_as_user`)](#9-scopes-access_as_user)
10. [Troubleshooting](#10-troubleshooting)
11. [Known issues](#11-known-issues)

## 1. The task and where each requirement is implemented

| # | Requirement | Where |
|---|---|---|
| 1 | Register the API as an Entra app; note tenant ID, client ID, audience | Azure portal ([section 5](#5-set-up-entra-id-azure-portal)); values read by [`EntraIdOptions.cs`](QuotesApi/Auth/EntraIdOptions.cs) |
| 2 | `AddAuthentication().AddJwtBearer(...)` | [`AuthenticationExtensions.cs`](QuotesApi/Auth/AuthenticationExtensions.cs): `AddAuthentication` and `AddJwtBearer(AuthSchemes.EntraId, ...)` |
| 3 | `Authority = "https://login.microsoftonline.com/{tenant}/v2.0"` | Built by `EntraIdOptions.Authority`, set as `options.Authority` in `AuthenticationExtensions.cs` |
| 4 | The right `ValidAudience` | `EntraIdOptions.ValidAudiences` (client ID for v2.0 tokens, `api://{client-id}` for v1.0 tokens) |
| 5 | API trusts Entra tokens; test with `az account get-access-token --resource {app-id}` | Verified manually: `POST /api/quotes` with an `az` token returned **201 Created** |
| 6 | Keep both schemes: own JWT for internal callers, Entra JWT for SPA users | `AddJwtBearer(AuthSchemes.LocalJwt, ...)` (Day 2 rules, unchanged) and `AddJwtBearer(AuthSchemes.EntraId, ...)` |
| 7 | `AddPolicyScheme` picks the scheme from the issuer claim | `AddPolicyScheme(AuthSchemes.Selector, ...)` with `ForwardDefaultSelector` → [`AuthSchemes.SelectScheme`](QuotesApi/Auth/AuthSchemes.cs) |
| — | Wired up at startup | [`Program.cs`](QuotesApi/Program.cs): `builder.Services.AddApiAuthentication(builder.Configuration)` |

## 2. How it works

```
Authorization: Bearer <token>
        │
        ▼
 LocalOrEntra  (AddPolicyScheme, the default scheme)
 reads the token's "iss" claim without trusting it
        │
        ├─ iss = https://login.microsoftonline.com/{tenant}/v2.0  ─┐
        ├─ iss = https://sts.windows.net/{tenant}/                ─┴─► EntraId
        │                                                              • signing keys downloaded from
        │                                                                {Authority}/.well-known/openid-configuration
        │                                                              • issuer = your tenant only
        │                                                              • audience = this API
        │                                                              • RS256 only, not expired
        │
        └─ anything else, or no token ──────────────────────────────► LocalJwt (Day 2)
                                                                       • HS256 with Jwt:SigningKey
                                                                       • issuer QuotesApi, audience QuotesApi.Clients
```

- The issuer only decides **which validator runs**. The chosen validator still checks the signature, issuer,
  audience, algorithm and expiry. A token that fakes an Entra `iss` is rejected by the Entra validator (tested).
- Two issuers are accepted because Entra issues two token versions. **v2.0** tokens use
  `login.microsoftonline.com/{tenant}/v2.0`. **v1.0** tokens use `sts.windows.net/{tenant}/`: they're the
  default for a new app registration, and `az account get-access-token` returns them.
- Only tokens from **your tenant** are accepted. `common` / `organizations` are refused at startup.
- Microsoft rotates its signing keys; the API downloads and caches them automatically.
- Entra is **optional**: with `EntraId:TenantId` and `EntraId:ClientId` empty, only `LocalJwt` is registered
  and the API behaves exactly like Day 2 Piece 7.
- The quote endpoints didn't change. They already call `.RequireAuthorization()`, which now accepts either token.

## 3. Files added and changed

Compared with Day 2 Piece 7:

| File | Status | What |
|---|---|---|
| `QuotesApi/Auth/EntraIdOptions.cs` | **New** | Reads the `EntraId` settings; builds `Authority`, `ValidIssuers`, `ValidAudiences`; fails fast on bad configuration |
| `QuotesApi/Auth/AuthSchemes.cs` | **New** | Scheme names (`LocalOrEntra`, `LocalJwt`, `EntraId`) and `SelectScheme`, the issuer rule |
| `QuotesApi/Auth/AuthenticationExtensions.cs` | Changed | `AddJwtAuthentication` → `AddApiAuthentication`: policy scheme + two JWT bearer schemes |
| `QuotesApi/Program.cs` | Changed | Calls `AddApiAuthentication` |
| `QuotesApi/appsettings.json` | Changed | New `EntraId` section |
| `QuotesApi/Extensions/AuthEndpointExtensions.cs` | Changed | New `GET /api/auth/me` |
| `QuotesApi/Contracts/MeResponse.cs` | **New** | Response of `/api/auth/me` |
| `tests/QuotesApi.Tests/*` | Copied from Day 2 Piece 7 | All 57 earlier tests |
| `tests/QuotesApi.Tests/Infrastructure/QuotesApiFactory.cs` | Changed | No longer `sealed`; new `ConfigureTestHost` hook for derived factories |
| `tests/QuotesApi.Tests/Infrastructure/EntraIdApiFactory.cs` | **New** | Test API with Entra enabled for a fake tenant and a test RSA key |
| `tests/QuotesApi.Tests/EntraIdAuthTests.cs` | **New** | 21 Entra tests |

## 4. Endpoints

| Endpoint | Auth | Notes |
|---|---|---|
| `GET /api/quotes`, `GET /api/quotes/{id}` | Public | Unchanged |
| `POST /api/quotes`, `DELETE /api/quotes/{id}` | `LocalJwt` **or** `EntraId` token | 401 without a valid token |
| `POST /api/auth/login`, `/refresh`, `/logout` | Public | Day 2 local login and refresh token rotation, unchanged |
| `GET /api/auth/me` | `LocalJwt` **or** `EntraId` token | **New.** Shows which scheme accepted the token |

Example `/api/auth/me` response for an Entra token:

```json
{
  "scheme": "EntraId",
  "issuer": "https://sts.windows.net/<tenant-id>/",
  "subject": "<per-app user id>",
  "objectId": "<user's object id in the tenant>",
  "name": "<display name>",
  "email": "<user@yourtenant>"
}
```

For a Day 2 token, `scheme` is `LocalJwt` and `email` is the seed user's email.

## 5. Set up Entra ID (Azure portal)

### 5.1 Azure account and tenant
1. Sign up at <https://azure.microsoft.com/free> (app registrations are free).
2. Sign-up creates a tenant (**Default Directory**). In <https://portal.azure.com> open
   **Microsoft Entra ID → Overview** and copy the **Tenant ID**.

### 5.2 Register the API
1. **Microsoft Entra ID → App registrations → + New registration**
   - Name: `QuotesApi`
   - Supported account types: *Accounts in this organizational directory only (Single tenant)*
   - Redirect URI: leave empty → **Register**
2. On **Overview** copy the **Application (client) ID** and **Directory (tenant) ID**.
3. **Expose an API**
   - *Application ID URI* → **Add** → accept `api://<client-id>` → **Save**. This is the audience.
   - **+ Add a scope** → name `access_as_user`, *Admins and users* can consent, fill in the display
     names and descriptions → **Add scope**.
4. *(Optional)* **Manifest** → `"requestedAccessTokenVersion": 2` for v2.0 tokens. The API accepts both versions.

### 5.3 Allow the Azure CLI to get tokens for the API (for testing)
**Expose an API → + Add a client application** → client ID `04b07795-8ddb-461a-bbee-02f9e1bf7b46`
(Microsoft's Azure CLI) → tick `access_as_user` → **Add application**.
Without this, `az account get-access-token` fails with `AADSTS65001` (consent required).

### 5.4 The SPA (later)
1. New registration `QuotesSpa`, single tenant, redirect URI platform **Single-page application**
   (for example `http://localhost:5173`).
2. **API permissions → + Add a permission → My APIs → QuotesApi → Delegated → `access_as_user`**,
   then **Grant admin consent**.
3. In the SPA (MSAL.js), sign in and request the scope `api://<api-client-id>/access_as_user`, then send the
   access token as `Authorization: Bearer <token>`.

## 6. Configure the API

The values aren't secrets (the API only validates tokens), but User Secrets keep them out of git.
Run from `QuotesApi/`:

```powershell
dotnet user-secrets set "EntraId:TenantId" "<directory-tenant-id>"
dotnet user-secrets set "EntraId:ClientId" "<application-client-id>"
dotnet user-secrets set "EntraId:Audience" "api://<application-client-id>"   # optional, this is the default
dotnet user-secrets list
```

| Setting | Meaning |
|---|---|
| `EntraId:Instance` | Sign-in host, default `https://login.microsoftonline.com/` (change only for sovereign clouds) |
| `EntraId:TenantId` | Your directory; gives `Authority = {Instance}{TenantId}/v2.0` and the accepted issuers |
| `EntraId:ClientId` | The API's app registration; accepted audience of v2.0 tokens |
| `EntraId:Audience` | Application ID URI; accepted audience of v1.0 tokens (default `api://{ClientId}`) |

Startup fails with `Invalid Entra ID configuration: ...` if only one of TenantId/ClientId is set, if either
isn't a GUID, if TenantId is `common`/`organizations`, or if Instance isn't an https URL.

The Day 2 settings are still required (see Day 2 Piece 7):

```powershell
dotnet user-secrets set "Jwt:SigningKey" "<base64 of 32 random bytes>"
dotnet user-secrets set "SeedUser:Email" "dev@quotes.local"
dotnet user-secrets set "SeedUser:Password" "<choose a password>"
```

## 7. Run and test with a real Entra token

```powershell
# Terminal 1: run the API (Development profile, so User Secrets are loaded)
cd day-3\piece-1\QuotesApi
dotnet run          # listens on http://localhost:5235
```

```powershell
# Terminal 2: install the Azure CLI once (winget install Microsoft.AzureCLI), then open a new terminal
az login --tenant <directory-tenant-id> --allow-no-subscriptions
$entra = az account get-access-token --resource api://<application-client-id> --query accessToken -o tsv

# Who am I? → "scheme": "EntraId"
curl.exe -H "Authorization: Bearer $entra" http://localhost:5235/api/auth/me

# Create a quote as an Entra user → 201 Created
curl.exe -i -X POST -H "Authorization: Bearer $entra" -H "Content-Type: application/json" `
  -d '{\"author\":\"Seneca\",\"text\":\"Luck is what happens when preparation meets opportunity.\"}' `
  http://localhost:5235/api/quotes

# Day 2 login still works → "scheme": "LocalJwt"
$login = curl.exe -s -X POST -H "Content-Type: application/json" `
  -d '{\"email\":\"dev@quotes.local\",\"password\":\"<password>\"}' `
  http://localhost:5235/api/auth/login | ConvertFrom-Json
curl.exe -H "Authorization: Bearer $($login.access_token)" http://localhost:5235/api/auth/me
```

To inspect a token (`iss`, `aud`, `scp`, `exp`), paste it into <https://jwt.ms>. It's decoded in the browser.

**Result:** `POST /api/quotes` with an Entra token from `az account get-access-token` returned **201 Created**.

## 8. Automated tests

```powershell
cd day-3\piece-1
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests
dotnet test tests\QuotesApi.Tests --filter "FullyQualifiedName~EntraIdAuthTests"   # Entra tests only
```

The Entra tests run **offline**. `EntraIdApiFactory` enables Entra for a fake tenant and gives the `EntraId`
scheme a test RSA key instead of downloading Microsoft's keys. Everything else is production code: the scheme
selector, issuer, audience, algorithm and lifetime checks.

| Test | Expected |
|---|---|
| v2.0 Entra token can create a quote; `/me` reports `EntraId` | 201 / `EntraId` |
| v1.0 Entra token (what `az` returns) | accepted |
| Day 2 local token while Entra is enabled | 201 / `LocalJwt` |
| Entra token for another API (wrong audience) | 401 |
| Entra token signed with an unknown key | 401 |
| Expired Entra token | 401 |
| Token from another tenant | 401 |
| Forged token: Entra issuer but HS256-signed | 401 |
| No token | 401 with `WWW-Authenticate: Bearer` |
| `SelectScheme`: no header, Basic, garbage, malformed → `LocalJwt`; Entra issuer → `EntraId`; Entra disabled → `LocalJwt` | as listed |
| Config: not set → disabled; `common` / `organizations` / missing tenant / missing client ID → startup error | as listed |

Total: 78 tests (57 from Day 2 Piece 7 + 21 new). See [Known issues](#11-known-issues).

## 9. Scopes (`access_as_user`)

- A **scope** is a delegated permission: an app may call this API **on behalf of a signed-in user**.
- It's defined under **Expose an API** and requested by the client (the SPA asks for
  `api://<client-id>/access_as_user`; `az` gets it because the Azure CLI was pre-authorized in step 5.3).
- Microsoft writes granted scopes into the token's `scp` claim, for example `"scp": "access_as_user"`.
- **The API doesn't check `scp` yet.** It accepts any valid token from your tenant whose audience is this API.
  That meets this task. Requiring `access_as_user` (403 if missing) is a possible next step with an
  authorization policy; it would also allow finer permissions later (for example read vs. write).

## 10. Troubleshooting

| Symptom | Cause / fix |
|---|---|
| `az` not recognized | Open a new terminal after installing the Azure CLI |
| `az login`: no subscriptions found | Add `--allow-no-subscriptions` |
| `AADSTS65001` (consent required) | Azure CLI not added as a client application ([5.3](#53-allow-the-azure-cli-to-get-tokens-for-the-api-for-testing)) |
| `AADSTS500011` (resource not found) | Application ID URI not saved, or typo in `--resource` |
| 401 `invalid_token` … audience is invalid | `EntraId:Audience` doesn't match your Application ID URI |
| 401 `invalid_token` … issuer is invalid | Token from another tenant: `az login --tenant <your tenant>` |
| 401 `invalid_token` … signature key was not found | Token not signed by your tenant's keys (fake or wrong tenant) |
| Startup: `Jwt:SigningKey is missing` | Not running as Development (User Secrets not loaded); use `dotnet run` |
| Startup: `Invalid Entra ID configuration` | TenantId/ClientId missing, not a GUID, or `common` |
| `grep` / `head` not recognized in PowerShell | Use `Select-String` / `Select-Object -First` |

## 11. Known issues

- **One test fails (77 of 78 pass):** `EntraV1Token_FromAzCli_IsAccepted`. `appsettings.json` contains the real
  `EntraId:Audience`, and the test factory overrides only the tenant and client IDs, so the test API expects the
  real audience instead of the fake one. The running API isn't affected. Fix either by emptying the `EntraId`
  values in `appsettings.json` (User Secrets already supply them) or by adding
  `builder.UseSetting("EntraId:Audience", AppIdUri);` to `EntraIdApiFactory.ConfigureTestHost`.
- **Tenant and client IDs are committed** in `appsettings.json`. They aren't secrets, but they identify the tenant.
  Moving them to User Secrets only (empty strings in `appsettings.json`) avoids that.

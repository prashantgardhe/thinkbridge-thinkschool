# Day 3 · Piece 1 — Entra ID as an identity provider (alongside the API's own JWT)

The API now accepts **two kinds of bearer token** on every protected endpoint:

| Caller | Token comes from | Scheme |
|---|---|---|
| Internal callers (scripts, other services) | `POST /api/auth/login` on this API (HS256, from Day 2) | `LocalJwt` |
| SPA users | Microsoft Entra ID (Azure AD) sign-in (RS256) | `EntraId` |

A policy scheme (`LocalOrEntra`, the default) reads the token's `iss` claim and forwards the request:

```
Authorization: Bearer <token>
        │
        ▼
 LocalOrEntra (AddPolicyScheme): read "iss", don't trust it yet
        ├─ iss = https://login.microsoftonline.com/{tenant}/v2.0  ─┐
        ├─ iss = https://sts.windows.net/{tenant}/                ─┴─► EntraId  (Entra signing keys, audience = this API)
        └─ anything else, or no token                              ───► LocalJwt (Day 2 HS256 key)
```

The issuer only decides **which validator runs**. That validator still checks signature, issuer, audience,
algorithm and expiry, so a forged `iss` just means the token is rejected by the Entra validator.

`GET /api/auth/me` (authenticated) shows which scheme accepted the token and the caller's main claims.

Entra is **optional**: with `EntraId:TenantId` and `EntraId:ClientId` empty, the API behaves exactly like Day 2 Piece 7.

## 1. Register the API in Entra ID (Azure portal)

1. **Microsoft Entra ID → App registrations → New registration**
   Name `QuotesApi`, *Accounts in this organizational directory only* (single tenant), no redirect URI.
2. On **Overview** note the **Directory (tenant) ID** and **Application (client) ID**.
3. **Expose an API → Add** the Application ID URI (accept `api://<client-id>`). This is the audience.
4. **Expose an API → Add a scope**, for example `Quotes.ReadWrite` (admins and users can consent).
5. *(Optional, for v2 tokens)* **Manifest** → set `"requestedAccessTokenVersion": 2`.
   The API accepts both v1 and v2 tokens either way.
6. *(For testing with Azure CLI)* **Expose an API → Add a client application** →
   `04b07795-8ddb-461a-bbee-02f9e1bf7b46` (Azure CLI), tick the scope.

The SPA gets its **own** app registration (platform *Single-page application*, redirect URI of the SPA)
with **API permissions → My APIs → QuotesApi → Quotes.ReadWrite**.

## 2. Configure the API

None of these values are secrets (the API only *validates* tokens, it needs no client secret).
Put them in User Secrets so your tenant isn't committed. Run from `QuotesApi/`:

```powershell
dotnet user-secrets set "EntraId:TenantId" "<directory-tenant-id>"
dotnet user-secrets set "EntraId:ClientId" "<application-client-id>"
# Only if your Application ID URI is not api://<client-id>:
dotnet user-secrets set "EntraId:Audience" "<application-id-uri>"
```

| Setting | Used for |
|---|---|
| `EntraId:Instance` | Default `https://login.microsoftonline.com/` (change only for sovereign clouds) |
| `EntraId:TenantId` | `Authority = {Instance}{TenantId}/v2.0`; signing keys are downloaded from its `.well-known/openid-configuration` |
| `EntraId:ClientId` | Accepted audience of v2.0 tokens |
| `EntraId:Audience` | Accepted audience of v1.0 tokens (defaults to `api://{ClientId}`) |

Startup fails with a clear message if only one of TenantId/ClientId is set, if either isn't a GUID, or if
TenantId is `common`/`organizations` (that would accept tokens from every tenant).

The Day 2 settings (`Jwt:SigningKey`, `SeedUser:*`) are still required; see Day 2 Piece 7.

## 3. Test with a real Entra token

```powershell
cd QuotesApi
dotnet run   # note the http://localhost:<port> it prints

az login --tenant <directory-tenant-id>
$entra = az account get-access-token --resource api://<application-client-id> --query accessToken -o tsv

# Entra token → EntraId scheme
curl.exe -H "Authorization: Bearer $entra" http://localhost:<port>/api/auth/me
curl.exe -X POST -H "Authorization: Bearer $entra" -H "Content-Type: application/json" `
  -d '{\"author\":\"Seneca\",\"text\":\"Luck is what happens when preparation meets opportunity.\"}' `
  http://localhost:<port>/api/quotes

# Own token → LocalJwt scheme (unchanged from Day 2)
$login = curl.exe -s -X POST -H "Content-Type: application/json" `
  -d '{\"email\":\"dev@quotes.local\",\"password\":\"<password>\"}' http://localhost:<port>/api/auth/login | ConvertFrom-Json
curl.exe -H "Authorization: Bearer $($login.access_token)" http://localhost:<port>/api/auth/me
```

To inspect any token, paste it into <https://jwt.ms> (decoded locally in the browser).

## 4. Build and test

```powershell
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests
```

`EntraIdAuthTests` run fully offline: `EntraIdApiFactory` enables Entra for a fake tenant and hands the
`EntraId` scheme a test RSA key instead of downloading Microsoft's keys. They cover v1 and v2 tokens,
wrong audience, unknown signing key, expiry, another tenant, a forged HS256 "Entra" token, local tokens
still working, scheme selection and configuration validation. All Day 2 Piece 7 tests still pass.

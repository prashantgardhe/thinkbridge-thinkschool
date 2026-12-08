# Day 2 · Piece 7 — Refresh tokens with rotation (built on Piece 6 JWT auth)

`POST /api/auth/login` returns `{ access_token, refresh_token, expires_in }`.
`POST` and `DELETE` on `/api/quotes` require `Authorization: Bearer <access_token>`; `GET` is public.

| Endpoint | Body | Result |
|---|---|---|
| `POST /api/auth/login` | `{ "email", "password" }` | 200 + new token pair (starts a new token family) |
| `POST /api/auth/refresh` | `{ "refresh_token" }` | 200 + new pair; the old refresh token is revoked. 401 if unknown, expired, revoked or reused |
| `POST /api/auth/logout` | `{ "refresh_token" }` | Always 204; every active token in that token's family (the session) is revoked |

- Access tokens last **15 minutes**; refresh tokens last **7 days** (`Jwt:RefreshTokenDays`).
- Only the **SHA-256 hash** of each refresh token is stored (`RefreshTokens` table); raw tokens are never stored or logged.
- **Rotation:** each refresh token works once. Refreshing returns a new one in the same *family*.
- **Reuse detection:** presenting an already-rotated token revokes **every** token in its family
  and logs a `RefreshTokenReuseDetected` warning (event id 4001). The user must log in again.
- Two simultaneous refreshes with the same token: one wins; the other counts as reuse, so the family is revoked.

## 1. Local secrets (never committed)

Secrets live in .NET User Secrets (`%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`), not in the repo.
Run from `QuotesApi/`:

```powershell
# 256-bit random signing key (Windows PowerShell 5.1 compatible)
$b = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($b); $rng.Dispose()
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($b))

# Development-only test account (there is no registration endpoint)
dotnet user-secrets set "SeedUser:Email" "dev@quotes.local"
dotnet user-secrets set "SeedUser:Password" "<choose a password>"

dotnet user-secrets list
```

On startup in the **Development** environment, the app creates `SeedUser:Email` with a BCrypt hash of
`SeedUser:Password` if that user does not exist yet (re-running never creates duplicates). In any other
environment, or when the settings are absent, nothing is seeded.

Changing `SeedUser:Password` later does **not** update an existing user. Delete the row from `Users` first.

In production, set `Jwt__SigningKey` as an environment variable or from a secret store.
The app refuses to start if the key is missing, not Base64, or shorter than 32 bytes.

## 2. Database

Migrations are applied automatically at startup. To apply them manually:

```powershell
cd QuotesApi
dotnet ef database update
dotnet ef migrations list
```

## 3. Build and test

```powershell
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests --logger "console;verbosity=normal"
```

Tests use a temporary SQLite file and a signing key generated per test run. They never read User Secrets.

## 4. Manual testing

Start the API (Development, http://localhost:5235):

```powershell
cd QuotesApi
dotnet run --launch-profile http
```

### curl (Git Bash)

```bash
B=http://localhost:5235

curl -i $B/api/quotes                                                # 200, no token needed

curl -i -X POST $B/api/quotes -H "Content-Type: application/json" \
     -d '{"author":"Seneca","text":"Begin at once to live."}'        # 401, WWW-Authenticate: Bearer

TOKEN=$(curl -s -X POST $B/api/auth/login -H "Content-Type: application/json" \
     -d '{"email":"dev@quotes.local","password":"<your password>"}' \
     | python -c "import json,sys;print(json.load(sys.stdin)['access_token'])")

curl -i -X POST $B/api/quotes -H "Content-Type: application/json" -H "Authorization: Bearer $TOKEN" \
     -d '{"author":"Seneca","text":"Begin at once to live."}'        # 201 Created

curl -i -X DELETE $B/api/quotes/1 -H "Authorization: Bearer $TOKEN"  # 204 No Content
```

### Expired token

Start the API with 1-minute tokens, log in, wait more than 60 seconds, then retry:

```powershell
dotnet run --launch-profile http -- --Jwt:AccessTokenMinutes=1
```

```bash
curl -s -D - -o /dev/null -X POST $B/api/quotes -H "Content-Type: application/json" \
     -H "Authorization: Bearer $TOKEN" -d '{"author":"a","text":"b"}'
# HTTP/1.1 401 Unauthorized
# WWW-Authenticate: Bearer error="invalid_token", error_description="The token expired at '...'"
```

`-i` prints the response headers with the body. `-D - -o /dev/null` prints only the headers.
`ClockSkew` is zero, so the token is rejected the moment it expires.

### PowerShell

```powershell
$B = "http://localhost:5235"
$login = Invoke-RestMethod -Method Post "$B/api/auth/login" -ContentType "application/json" `
    -Body '{"email":"dev@quotes.local","password":"<your password>"}'
$headers = @{ Authorization = "Bearer $($login.access_token)" }

Invoke-RestMethod "$B/api/quotes"                                    # public
Invoke-RestMethod -Method Post "$B/api/quotes" -Headers $headers -ContentType "application/json" `
    -Body '{"author":"Seneca","text":"Begin at once to live."}'
Invoke-WebRequest -Method Delete "$B/api/quotes/1" -Headers $headers -UseBasicParsing | Select-Object StatusCode

# Without a token: show the status code and the WWW-Authenticate header
try {
    Invoke-WebRequest -Method Post "$B/api/quotes" -ContentType "application/json" `
        -Body '{"author":"a","text":"b"}' -UseBasicParsing
} catch {
    $_.Exception.Response.StatusCode.value__
    $_.Exception.Response.Headers["WWW-Authenticate"]
}
```

### Refresh, rotation, reuse and logout (Git Bash)

```bash
B=http://localhost:5235; H="Content-Type: application/json"
json() { python -c "import json,sys;print(json.load(sys.stdin)['$1'])"; }

R1=$(curl -s -X POST $B/api/auth/login -H "$H" \
     -d '{"email":"dev2@quotes.local","password":"<your password>"}' | json refresh_token)

# Rotate: R1 -> R2 (200, new pair)
R2=$(curl -s -X POST $B/api/auth/refresh -H "$H" -d "{\"refresh_token\":\"$R1\"}" | json refresh_token)

# Reuse R1 -> 401, and the whole family is revoked (watch the app console for the SECURITY warning)
curl -s -o /dev/null -w "%{http_code}\n" -X POST $B/api/auth/refresh -H "$H" -d "{\"refresh_token\":\"$R1\"}"

# R2 is now dead too -> 401
curl -s -o /dev/null -w "%{http_code}\n" -X POST $B/api/auth/refresh -H "$H" -d "{\"refresh_token\":\"$R2\"}"

# Logout (always 204); afterwards that refresh token returns 401
curl -s -o /dev/null -w "%{http_code}\n" -X POST $B/api/auth/logout -H "$H" -d "{\"refresh_token\":\"$R2\"}"
```

### Refresh and logout (PowerShell)

```powershell
$B = "http://localhost:5235"
$login = Invoke-RestMethod -Method Post "$B/api/auth/login" -ContentType "application/json" `
    -Body '{"email":"dev2@quotes.local","password":"<your password>"}'

$body = @{ refresh_token = $login.refresh_token } | ConvertTo-Json
$new  = Invoke-RestMethod -Method Post "$B/api/auth/refresh" -ContentType "application/json" -Body $body

$logoutBody = @{ refresh_token = $new.refresh_token } | ConvertTo-Json
Invoke-WebRequest -Method Post "$B/api/auth/logout" -ContentType "application/json" -Body $logoutBody `
    -UseBasicParsing | Select-Object StatusCode
```

## Notes

- A successful `POST /api/quotes` returns **201 Created** (the existing API contract), not 200.
- Access tokens are stateless JWTs: after logout or a reuse revocation, an already-issued access token
  stays valid until it expires (at most 15 minutes).
- Expired and revoked refresh-token rows are kept; there is no cleanup job yet.
- If a refresh response is lost on the way to the client (network drop after the server committed),
  the client still holds the old token. Using it then counts as reuse, so the user must log in again.

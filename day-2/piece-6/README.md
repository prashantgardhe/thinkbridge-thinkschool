# Day 2 · Piece 6 — JWT auth (own issuer)

`POST /api/auth/login` returns `{ access_token, refresh_token, expires_in }`.
`POST` and `DELETE` on `/api/quotes` require `Authorization: Bearer <access_token>`; `GET` is public.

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

## Notes

- The refresh token is a random, opaque 256-bit value. It is only **issued**: there is no refresh
  endpoint and it is not stored, so it cannot be used yet.
- A successful `POST /api/quotes` returns **201 Created** (the existing API contract), not 200.

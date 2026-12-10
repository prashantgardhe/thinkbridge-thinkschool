# Day 4 · Piece 4 — Serilog with correlation IDs

The Quotes API now logs through **Serilog**, not the default .NET logger. It follows two rules:

1. **Structured.** Values are passed as named properties, never glued into the text.
2. **Correlated.** Every log line written during one request carries the same `TraceId`.

Log levels are set per category in `appsettings.json`.

The code starts from Day 4 Piece 2 (same API, same tests, .NET 10). Only the logging changed.

## What changed

| File | Change |
|---|---|
| `QuotesApi/QuotesApi.csproj` | Added `Serilog.AspNetCore` 10.0.0 and `Serilog.Sinks.Console` 6.1.2. The 10.x line matches .NET 10: Serilog.AspNetCore 11.x pulls in .NET 11 libraries that have a known security advisory. `Serilog.Sinks.ApplicationInsights` comes later. |
| `QuotesApi/Program.cs` | `AddSerilog(...)` replaces the default logger. It reads levels and sinks from configuration and adds `Enrich.FromLogContext()`. A small middleware pushes `TraceId` for each request, and `UseSerilogRequestLogging()` writes one summary line per request. |
| `QuotesApi/appsettings.json` | The `Logging` section is replaced by a `Serilog` section with levels per category and a console format that shows the `TraceId`. |
| `QuotesApi/appsettings.Development.json` | EF Core SQL (`Microsoft.EntityFrameworkCore.Database.Command`) is turned on at `Debug`, in Development only. |
| `QuotesApi/Extensions/QuoteEndpointExtensions.cs` | The create endpoint logs `Created quote {QuoteId} for user {UserId}`. |
| `tests/.../InMemoryLogSink.cs`, `QuotesApiFactory.cs` | Tests capture every Serilog event, with its properties. |
| `tests/.../LoggingTests.cs` | 4 new tests, covering the two rules and the levels. |

**Removed from the copy:** `bin/` and `obj/` (build output) and the `coverlet.collector` package. This piece doesn't measure coverage. `global.json` was added back to pin the .NET 10 SDK.

## The two rules, explained

### 1. Structured: properties, not strings

```csharp
// ✅ Structured: QuoteId and UserId are stored as separate, searchable fields
logger.LogInformation("Created quote {QuoteId} for user {UserId}", quote.Id, ownerId);

// ❌ Interpolated: one flat string; nobody can search "all logs for QuoteId 42"
logger.LogInformation($"Created quote {quote.Id} for user {ownerId}");
```

Both print the same text to the console. The difference is what a log store (Application Insights, Seq, Elastic) receives:

- **Structured:** the template plus `QuoteId = 42` and `UserId = "local:1"`. You can filter, group and alert on those fields.
- **Interpolated:** just the finished text.

Every log call in this API was already structured. The test `CreateQuote_LogsQuoteIdAndUserIdAsStructuredProperties` keeps it that way for the create log.

### 2. Correlated: one TraceId per request

```csharp
app.Use((context, next) =>
{
    using (LogContext.PushProperty("TraceId", context.TraceIdentifier))
        return next(context);
});
```

- `LogContext.PushProperty` attaches `TraceId` to every log line written until the `using` block ends, which is the end of the request.
- `Enrich.FromLogContext()` is what copies it onto each event.
- The middleware is **first** in the pipeline, so the request summary line and unhandled-exception logs get the `TraceId` too.

With many requests running at once, their log lines interleave. Filtering by one `TraceId` gives you exactly one request's story:

```
[10:15:02 INF] 0HNB3K2:00000003 QuotesApi.Infrastructure.QuoteRepository: Created quote with ID 42
[10:15:02 INF] 0HNB3K2:00000003 QuotesApi.Endpoints.Quotes: Created quote 42 for user local:1
[10:15:02 INF] 0HNB3K2:00000003 Serilog.AspNetCore.RequestLoggingMiddleware: HTTP POST /api/quotes responded 201 in 38.2 ms
```

### Log levels per category (`appsettings.json` → `Serilog:MinimumLevel`)

| Category | All environments | Development |
|---|---|---|
| Default (our code, `QuotesApi.*`) | Information | Information |
| `Microsoft.AspNetCore` | **Warning**: its Information output is very chatty | Warning |
| `Microsoft.EntityFrameworkCore.Database.Command` (SQL text) | Warning | **Debug**: shows every SQL command |
| `Microsoft`, `System`, other EF Core | Warning | Warning |
| `Microsoft.Hosting.Lifetime` | Information ("Now listening on…") | Information |

To change a level, edit the JSON. No code change is needed.

## Tests

| Test | Proves |
|---|---|
| `CreateQuote_LogsQuoteIdAndUserIdAsStructuredProperties` | `QuoteId` and `UserId` are real properties with the right values. |
| `OneRequest_EveryLogLineSharesOneTraceId_AndTwoRequestsGetDifferentOnes` | The endpoint line, the repository line and the request summary of one request share a `TraceId`. The next request gets a different one. |
| `EveryLogLineWrittenDuringARequest_HasATraceId` | None of our own log lines is missing a `TraceId`. |
| `MicrosoftAspNetCore_LogsOnlyWarningsAndAbove` | No ASP.NET Core Information lines, and no SQL lines outside Development. |

I checked these tests on purpose: removing the `TraceId` middleware fails the two correlation tests.
Totals: 73 unit tests and 41 integration tests, all passing.

## How to test

**A. Automated tests.** Needs the .NET 10 SDK and Docker Desktop running.

```bash
cd day-4/piece-4
dotnet test tests/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj
dotnet test tests/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj
```

To run only the logging tests: `dotnet test tests/Quotes.Tests.Integration --filter "FullyQualifiedName~LoggingTests"`

**B. See it in the console.** Needs LocalDB, and the same User Secrets as the earlier pieces: `Jwt:SigningKey`, `SeedUser:Email` and `SeedUser:Password`.

1. `cd day-4/piece-4/QuotesApi`, then `dotnet run --launch-profile http`. The API listens on `http://localhost:5235`.
2. Log in with the seed user: `POST http://localhost:5235/api/auth/login` with body `{"email":"<seed email>","password":"<seed password>"}`. Copy the `access_token`.
3. Create a quote: `POST http://localhost:5235/api/quotes` with the header `Authorization: Bearer <token>` and body `{"author":"Seneca","text":"Begin at once to live."}`.
4. In the console, check that:
   - every line of that request shows the **same** `TraceId` (for example `0HNB3K2:00000003`);
   - the line `Created quote 42 for user local:1` is there;
   - the summary line `HTTP POST /api/quotes responded 201 in … ms` is there;
   - in Development, the SQL `INSERT` appears as a `DBG` line from EF Core;
   - there are no ASP.NET Core `INF` lines like "Request starting…" or "Executing endpoint…".
5. Send a second request and check that it gets a **different** `TraceId`.
6. Optional: run with `ASPNETCORE_ENVIRONMENT=Production`. The SQL lines disappear.

## CI

Workflow [`.github/workflows/day-4-4.yml`](../../.github/workflows/day-4-4.yml), job `Build and test (Serilog)`.

- **Runs on:** pushes and PRs that touch `day-4/piece-4/`.
- **Steps:** builds, runs the unit tests and the integration tests (SQL Server in Docker), and uploads the `.trx` results as the artifact `day-4-4-test-results`.

# Day 2 · Piece 2 — async/await with cancellation through every layer

**Exercise:** every async method that does I/O takes a `CancellationToken` as its last parameter,
and the request's abort signal must flow all the way down to EF Core. Prove it with a test that
cancels a request while it is in progress.

Starting point: a copy of the Day 1.7 Collections API.

## Architecture

Minimal API endpoints call the repository, which uses EF Core with SQLite. There are no controllers
and no service layer, and none were added.

```
HttpContext.RequestAborted
  → endpoint (CancellationToken parameter)   Extensions/CollectionEndpointExtensions.cs
  → ICollectionRepository                    Infrastructure/CollectionRepository.cs
  → EF Core (FirstOrDefaultAsync / SaveChangesAsync)
  → SQLite command
```

Collection endpoints: `POST /api/collections`, `POST /api/collections/{id}/items`,
`DELETE /api/collections/{id}/items/{quoteId}`.

## What was changed

| File | Change |
|---|---|
| `Infrastructure/ICollectionRepository.cs`, `CollectionRepository.cs` | The token is now **required** (`= default` removed), so no caller can silently drop it. `DbSet.AddAsync` became `Add`, because adding does no I/O; only `SaveChangesAsync` does. |
| `Middleware/ExceptionMiddleware.cs` | A request cancelled by the client is logged as **499** (Client Closed Request) instead of 200. It is never turned into a success or a 500. |
| `Program.cs` | `MigrateAsync(app.Lifetime.ApplicationStopping)`, `await app.RunAsync()`, and `public partial class Program` for tests. |

The endpoints already accepted a `CancellationToken`, so they did not need changes.
There was no `Task.Run`, `.Result`, `.Wait()` or `HttpClient` in the code to fix.

## How the cancellation test works

`tests/QuotesApi.Tests/CollectionCancellationTests.cs`:

1. An EF Core interceptor (`BlockingCommandInterceptor`) pauses one chosen SQL command inside EF Core
   and signals the test once it has started. No `Task.Delay` guessing is needed.
2. The test cancels the HTTP request.
3. It asserts that:
   - EF Core received a cancellable token, not `CancellationToken.None`.
   - The client call was cancelled.
   - The SQL command was cancelled, not completed.
   - The server recorded **499** and no exception escaped.
   - Nothing was saved to the database.

The 499 is checked on the server through a small test middleware, because the client never sees a
response for a request it cancelled.

**The test can fail:** replacing the token with `CancellationToken.None` in `CollectionRepository.AddAsync`
makes it fail.

## Run it

```powershell
cd D:\thinkSchool\day-2\piece-2
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests --logger "console;verbosity=normal"
```

## Tests: 10 passing

| File | Count | What it covers |
|---|---|---|
| `CollectionCancellationTests.cs` | 3 | Cancellation during the create INSERT, during the load before adding an item, and during the remove DELETE. |
| `CollectionEndpointsTests.cs` | 3 | Normal requests still work: 201, 200, 409, 204, 400 and 404. |
| `CollectionRepositoryCancellationTests.cs` | 4 | Each repository method stops when given an already-cancelled token. |

## Notes

- `ConfigureAwait(false)` was not added. This is ASP.NET Core application code, which has no
  synchronization context.
- The Quote endpoints in this copy already passed their tokens correctly and were not changed.

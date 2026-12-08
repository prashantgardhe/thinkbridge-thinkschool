# Day 2 · Piece 4 — Anemic to rich domain model

**Exercise:** turn the anemic `Quote` entity (public setters only) into a rich one:

- Text must be 1–1000 characters and Author 1–200.
- Text cannot change after creation.
- Deleting is a soft delete (a flag), not a physical delete.
- Construction goes through `Quote.Create(author, text)`, which returns either the quote or a domain error.

Starting point: a copy of `day-1/day-1.3/QuotesApi`.

> Why this matters, with a concrete bug the rich model prevents: [WHY.md](WHY.md)

## What changed

| File | Change |
|---|---|
| `QuotesApi/Domain/Quote.cs` | Private constructors. `Quote.Create` is the only way to build a quote: it trims, validates, and returns `Result<Quote>`. `Author` and `Text` are `private init`, so `quote.Text = ...` does not compile. Adds `IsDeleted` and `SoftDelete()`. |
| `QuotesApi/Domain/Result.cs` | **New.** `DomainError(Field, Message)` and a small `Result<T>`. No library. |
| `QuotesApi/Extensions/QuoteEndpointExtensions.cs` | `POST` calls `Quote.Create` and maps errors to a 400 `ValidationProblem`. The duplicate `Validate()` was removed. |
| `QuotesApi/Infrastructure/QuotesDbContext.cs` | Author max length 200. An `IsDeleted` column. A **global query filter**, so deleted quotes are hidden from every query. |
| `QuotesApi/Infrastructure/QuoteRepository.cs` | `DeleteAsync` calls `quote.SoftDelete()` instead of `Remove`. |
| `QuotesApi/Migrations/…_AddQuoteSoftDeleteAndAuthorLength` | Adds `IsDeleted INTEGER NOT NULL DEFAULT 0`. Existing rows become `IsDeleted = false`. |
| `QuotesApi/Program.cs` | `public partial class Program` for tests. |

## API behaviour changes

- **Author can now be up to 200 characters, instead of 100.** Requests that worked before still work.
- **DELETE keeps the row in the database.** It still returns 204. The quote then returns 404 and is left
  out of the list and its total count.
- **No route or request/response format changed.** There was no update endpoint, so none had to be removed.

## Run it

```powershell
cd D:\thinkSchool\day-2\piece-4
dotnet build QuotesApi
dotnet test tests\QuotesApi.Tests --logger "console;verbosity=normal"
cd QuotesApi; dotnet ef migrations list
```

Migrations are applied automatically at startup.

## Tests: 20 passing

| File | Count | What it covers |
|---|---|---|
| `Domain/QuoteTests.cs` | 14 | Pure domain tests: empty, whitespace and null values; 1000/1001-character Text and 200/201-character Author; valid and invalid `Create`; Text is init-only; `SoftDelete`. |
| `QuoteEndpointsTests.cs` | 5 | Create and read back. 400 with domain errors. Soft delete hides the quote but keeps the row. Deleting twice returns 404. The list count leaves out deleted quotes. |
| `MigrationTests.cs` | 1 | A row inserted under the old schema survives the migration and is still readable. |

## Notes

- The migration does not alter `Author`'s length in the database: SQLite stores both 100 and 200 as
  plain `TEXT`. The 200 limit is enforced by the domain and recorded in the EF model.
- The migration class is named `_20261208105743_…` by EF 11's code generator. It does no harm.

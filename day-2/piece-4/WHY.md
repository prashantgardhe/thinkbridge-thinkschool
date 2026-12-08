# Why a rich Quote?

**Before:** `Quote` was three public setters. The only validation was a private `Validate()` inside the POST handler in `QuoteEndpointExtensions`, so the rules lived in one endpoint, not in the type. Any other path — a seeder, a test, a future import endpoint — could write `new Quote { Text = "" }` and EF would save it. `DELETE` physically removed the row.

**After:** the only way to get a `Quote` is `Quote.Create(author, text)`. It trims, enforces Author 1–200 and Text 1–1000, and returns a `Result<Quote>` carrying `DomainError`s instead of throwing, so the endpoint just maps errors to a 400. `Text` is `private init`: once constructed, no code can change it — the compiler enforces it. `SoftDelete()` sets `IsDeleted`, and a global query filter hides deleted quotes from every query.

**What it bought:** invariants live in one place and cannot be bypassed; the rules are unit-tested in milliseconds without HTTP or a database; deletes are recoverable and auditable.

**The bug it catches:** someone adds `PUT /api/quotes/{id}` to fix typos: `quote.Text = request.Text; await db.SaveChangesAsync();`. With the anemic model this compiles, skips validation (an empty or 5,000-character text gets saved), and silently rewrites words already attributed to an author. With the rich model, `quote.Text = …` does not compile.

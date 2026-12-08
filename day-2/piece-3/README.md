# Day 2 · Piece 3 — Testing the domain layer

**Exercise:** test every invariant the `Collection` aggregate enforces with xUnit and FluentAssertions.
The tests are pure: no `DbContext`, no fixtures, no setup methods. The target is under 50 ms for the suite.

This folder contains only a test project. It tests the real `Collection` class from
[`../piece-2/QuotesApi/Domain/Collection.cs`](../piece-2/QuotesApi/Domain/Collection.cs) through a
project reference. Nothing was copied, and piece-2 was not changed.

## Project

| File | Purpose |
|---|---|
| `Tests.Domain/Tests.Domain.csproj` | `net11.0`, xUnit 2.9.3, FluentAssertions 7.2.0, and a reference to `..\..\piece-2\QuotesApi\QuotesApi.csproj`. |
| `Tests.Domain/Usings.cs` | Global `using` lines for FluentAssertions, `QuotesApi.Domain` and Xunit. |
| `Tests.Domain/CollectionTests.cs` | The six tests. |

**Why FluentAssertions 7.2.0:** version 8 and later need a paid licence for commercial use. 7.x is
Apache-2.0 and has the same API for these tests.

## The six tests

| Test | Rule |
|---|---|
| `Create_WithEmptyName_Throws` | `new Collection("", 1)` throws `ArgumentException` ("Collection name is required."). |
| `Create_WithNameLongerThan80Characters_Throws` | An 81-character name throws `ArgumentException`. |
| `AddItem_51stItem_Throws` | After 50 items, the 51st throws `InvalidOperationException`, and the count stays 50. |
| `AddItem_DuplicateQuoteId_Throws` | Adding the same quote ID twice throws `InvalidOperationException`. |
| `RemoveItem_NonExistentQuoteId_Throws` | Removing a missing quote ID throws `InvalidOperationException`. |
| `AddThenRemove_SameQuote_LeavesZeroItems` | Add, then remove, leaves `Items` empty. |

Each test checks the exact exception type **and message**, so it cannot pass because the code threw the
wrong error.

## Run it

```powershell
cd D:\thinkSchool\day-2\piece-3
dotnet build .\Tests.Domain\Tests.Domain.csproj
dotnet test .\Tests.Domain\Tests.Domain.csproj --logger "console;verbosity=normal"
```

## Results

- 6 passed, 0 failed.
- About 20 ms per run once warm. The first run after a build can take a few hundred milliseconds
  while FluentAssertions starts up.

## Not covered (possible additions)

These rules also exist in `Collection` but are outside the six required tests: a name shorter than 3
characters, `OwnerId` > 0, `QuoteId` > 0, name trimming, and `Rename` validation.

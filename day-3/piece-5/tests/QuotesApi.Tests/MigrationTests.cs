using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

public sealed class MigrationTests
{
    [Fact]
    public async Task ExistingQuote_FromBeforeSoftDelete_SurvivesMigrationAndIsReadable()
    {
        using var factory = new QuotesApiFactory();

        // 1. Build a database at the *old* schema (InitialCreate only) with a pre-existing row.
        await using (var db = factory.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261207000100_InitialCreate");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO Quotes (Id, Author, Text) VALUES (500, 'Legacy Author', 'Legacy text');");
        }
        SqliteConnection.ClearAllPools();

        // 2. Starting the API applies the pending AddQuoteSoftDelete migration.
        using var client = factory.CreateClient();

        // 3. The old row is intact, readable, and not deleted.
        var quote = await client.GetFromJsonAsync<QuoteResponse>("/api/quotes/500");
        Assert.Equal(new QuoteResponse(500, "Legacy Author", "Legacy text"), quote);

        await using var verify = factory.CreateDbContext();
        var row = await verify.Quotes.SingleAsync(q => q.Id == 500);
        Assert.False(row.IsDeleted);
    }
}

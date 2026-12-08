using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// Hosts the real API in memory against a throwaway SQLite file. Everything,
/// including DI registrations and startup migrations, is production code.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } =
        Path.Combine(Path.GetTempPath(), $"quotes-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={DatabasePath}");
    }

    /// <summary>A fresh DbContext on the same database, for arranging and asserting state.</summary>
    public QuotesDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlite($"Data Source={DatabasePath}")
            .Options);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            SqliteConnection.ClearAllPools(); // release the file handle so it can be deleted
            File.Delete(DatabasePath);
        }
    }
}

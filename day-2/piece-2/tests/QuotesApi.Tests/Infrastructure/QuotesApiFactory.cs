using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// Hosts the real API in memory against a throwaway SQLite file.
/// The only test additions are observers: an EF Core command interceptor that can
/// hold a SQL command in flight, and an outer middleware that records the outcome
/// of aborted requests. Endpoints, repositories, DbContext, middleware and
/// migrations are all production code.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"quotes-tests-{Guid.NewGuid():N}.db");

    public BlockingCommandInterceptor Interceptor { get; } = new();

    public AbortedRequestRecorder AbortedRequests { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={_databasePath}");

        builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<QuotesDbContext>(
                options => options.AddInterceptors(Interceptor));

            services.AddSingleton<IStartupFilter>(AbortedRequests);
        });
    }

    /// <summary>A fresh DbContext on the same database, for asserting persisted state.</summary>
    public QuotesDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlite($"Data Source={_databasePath}")
            .Options);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            SqliteConnection.ClearAllPools(); // release the file handle so it can be deleted
            File.Delete(_databasePath);
        }
    }
}

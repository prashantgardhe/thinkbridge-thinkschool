using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Common;
using QuotesApi.Tests.Fakes;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// Hosts the real API in memory. Two things are swapped for tests:
/// the clock (a fixed FakeClock) and the database (a throwaway SQLite file).
/// Everything else, including DI registrations and migrations, is production code.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset FixedNow =
        new(2026, 1, 15, 9, 30, 0, TimeSpan.Zero);

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"quotes-tests-{Guid.NewGuid():N}.db");

    public FakeClock Clock { get; } = new(FixedNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={_databasePath}");

        builder.ConfigureTestServices(services =>
        {
            // Replace the real SystemClock singleton with the test-controlled one.
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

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

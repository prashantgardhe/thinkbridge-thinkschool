using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration;

/// <summary>The test database itself: migrated at startup, in memory, and private to each test.</summary>
public sealed class DatabaseTests
{
    [Fact]
    public async Task Startup_FreshDatabase_AppliesEveryEfMigration()
    {
        // Arrange
        await using var api = new QuotesApiFactory();

        // Act: CreateClient boots the app, whose startup runs Database.MigrateAsync()
        using var client = api.CreateClient();

        // Assert
        var (all, applied, pending) = await api.QueryDbAsync(async db => (
            db.Database.GetMigrations().ToList(),
            (await db.Database.GetAppliedMigrationsAsync()).ToList(),
            (await db.Database.GetPendingMigrationsAsync()).ToList()));
        all.Should().NotBeEmpty();
        applied.Should().Equal(all);
        pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_FreshDatabase_CreatesEveryTable()
    {
        // Arrange
        await using var api = new QuotesApiFactory();
        using var client = api.CreateClient();

        // Act
        var tables = await api.QueryDbAsync(db => db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'")
            .ToListAsync());

        // Assert
        tables.Should().Contain(["Quotes", "Users", "RefreshTokens", "__EFMigrationsHistory"]);
    }

    [Fact]
    public async Task Database_UnderTest_IsInMemoryNotTheAppsFile()
    {
        // Arrange
        await using var api = new QuotesApiFactory();

        // Act
        var connectionString = await api.QueryDbAsync(db => Task.FromResult(db.Database.GetConnectionString()));

        // Assert
        connectionString.Should().Contain(":memory:");
    }

    [Fact]
    public async Task TwoTests_EachWithItsOwnFactory_DoNotSeeEachOthersData()
    {
        // Arrange: "test A" writes a quote into its own database
        await using var first = new QuotesApiFactory();
        var login = await first.LoginAsync();
        using var firstClient = first.CreateClient(login.AccessToken);
        (await firstClient.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Mine only.")))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Act: "test B" starts its own app
        await using var second = new QuotesApiFactory();
        using var secondClient = second.CreateClient();
        var page = await secondClient.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes");

        // Assert
        page!.TotalCount.Should().Be(0);
        (await first.QueryDbAsync(db => db.Quotes.CountAsync())).Should().Be(1);
    }
}

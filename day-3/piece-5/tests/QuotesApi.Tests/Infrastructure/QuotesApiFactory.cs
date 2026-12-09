using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// Hosts the real API in memory against a throwaway SQLite file, with a JWT signing
/// key generated fresh for this factory: tests never see development or production
/// secrets. Everything else, including DI, auth and migrations, is production code.
/// </summary>
public class QuotesApiFactory : WebApplicationFactory<Program>
{
    // Test-only credentials for a test-only database.
    public const string TestEmail = "tester@example.com";
    public const string TestPassword = "Correct-Horse-Battery-Staple-1";
    public const string OtherEmail = "someone.else@example.com";
    /// <summary>Listed in Jwt:AdminEmails, so this user's tokens carry the Quotes.Admin role.</summary>
    public const string ModeratorEmail = "moderator@example.com";

    public string DatabasePath { get; } =
        Path.Combine(Path.GetTempPath(), $"quotes-tests-{Guid.NewGuid():N}.db");

    private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not Development): User Secrets are not loaded and nothing is auto-seeded.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes", $"Data Source={DatabasePath}");
        builder.UseSetting("Jwt:SigningKey", _signingKey);
        builder.UseSetting("Jwt:AdminEmails:0", ModeratorEmail);

        builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(LogSink));
        ConfigureTestHost(builder);
    }

    /// <summary>Extra settings for derived factories (e.g. Entra ID); runs after the defaults above.</summary>
    protected virtual void ConfigureTestHost(IWebHostBuilder builder) { }

    /// <summary>Every log entry the app writes, for asserting on security events.</summary>
    public TestLogSink LogSink { get; } = new();

    /// <summary>A fresh DbContext on the same database, for arranging and asserting state.</summary>
    public QuotesDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlite($"Data Source={DatabasePath}")
            .Options);

    /// <summary>Creates the test user (idempotently) through the real seeding/hashing code.</summary>
    public async Task<User> SeedUserAsync(string email = TestEmail, string password = TestPassword)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        await DevelopmentUserSeeder.SeedAsync(users, email, password, CancellationToken.None);
        return (await users.GetByEmailAsync(email, CancellationToken.None))!;
    }

    /// <summary>Logs a user (default: the test user) in through POST /api/auth/login and returns the token pair.</summary>
    public async Task<LoginResponse> LoginAsync(string email = TestEmail)
    {
        await SeedUserAsync(email);
        using var client = CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(email, TestPassword));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    /// <summary>A client carrying a real access token obtained from POST /api/auth/login.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync(string email = TestEmail)
    {
        var login = await LoginAsync(email);
        var client = CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        return client;
    }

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

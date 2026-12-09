using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace Quotes.Tests.Integration.Infrastructure;

public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    public const string UserEmail = "user@example.com";
    public const string OtherUserEmail = "other@example.com";
    public const string Password = "Correct-Horse-Battery-Staple-1";

    // The in-memory database lives exactly as long as this connection stays open.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public QuotesApiFactory() => _connection.Open();

    public FakeClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing": no User Secrets, no development seeding.
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("EntraId:TenantId", "");  // local JWT only, whatever appsettings says
        builder.UseSetting("EntraId:ClientId", "");

        builder.ConfigureTestServices(services =>
        {
            // Swap the database: drop the app's SQLite-file registration, use the in-memory connection.
            services.RemoveAll<DbContextOptions<QuotesDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<QuotesDbContext>>();
            services.AddDbContext<QuotesDbContext>(options => options.UseSqlite(_connection));

            // Swap the clock.
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    /// <summary>A client carrying the given bearer token.</summary>
    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>Creates the user through the app's own seeding/BCrypt code.</summary>
    public async Task SeedUserAsync(string email = UserEmail)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        await DevelopmentUserSeeder.SeedAsync(users, email, Password, CancellationToken.None);
    }

    /// <summary>Seeds the user and signs in through POST /api/auth/login.</summary>
    public async Task<LoginResponse> LoginAsync(string email = UserEmail)
    {
        await SeedUserAsync(email);
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    /// <summary>Runs a query against this test's database, for arranging or asserting state.</summary>
    public async Task<T> QueryDbAsync<T>(Func<QuotesDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<QuotesDbContext>());
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync(); // the database is gone
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }
}

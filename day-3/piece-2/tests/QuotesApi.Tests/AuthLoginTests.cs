using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

public sealed class AuthLoginTests : IClassFixture<QuotesApiFactory>, IAsyncLifetime
{
    private readonly QuotesApiFactory _factory;
    private readonly HttpClient _client;

    public AuthLoginTests(QuotesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public async Task InitializeAsync() => await _factory.SeedUserAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Login_ValidCredentials_ReturnsAccessTokenRefreshTokenAndExpiresIn()
    {
        var response = await Login(QuotesApiFactory.TestEmail, QuotesApiFactory.TestPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Wire format: exactly the snake_case names the task specifies.
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        var accessToken = root.GetProperty("access_token").GetString()!;
        var refreshToken = root.GetProperty("refresh_token").GetString()!;
        Assert.Equal(900, root.GetProperty("expires_in").GetInt32());

        // The access token is an HS256 JWT with the expected claims and a 15-minute lifetime.
        var jwt = new JsonWebToken(accessToken);
        Assert.Equal("HS256", jwt.Alg);
        Assert.Equal("QuotesApi", jwt.Issuer);
        Assert.Equal(["QuotesApi.Clients"], jwt.Audiences);
        Assert.Equal(QuotesApiFactory.TestEmail, jwt.GetClaim("email").Value);
        Assert.False(string.IsNullOrEmpty(jwt.Subject));
        Assert.Equal(TimeSpan.FromSeconds(900), jwt.ValidTo - jwt.IssuedAt);

        // The refresh token is opaque (not a JWT): 32 random bytes, Base64Url-encoded.
        Assert.Equal(43, refreshToken.Length);
        Assert.DoesNotContain('.', refreshToken);
    }

    [Fact]
    public async Task Login_TwoLogins_IssueDifferentRefreshTokens()
    {
        var first = await ReadLogin(await Login(QuotesApiFactory.TestEmail, QuotesApiFactory.TestPassword));
        var second = await ReadLogin(await Login(QuotesApiFactory.TestEmail, QuotesApiFactory.TestPassword));

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
    }

    [Fact]
    public async Task Login_EmailIsCaseInsensitive()
    {
        var response = await Login("  TESTER@Example.com ", QuotesApiFactory.TestPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_InvalidPassword_Returns401()
    {
        var response = await Login(QuotesApiFactory.TestEmail, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmail_Returns401_IndistinguishableFromWrongPassword()
    {
        var unknownEmail = await Login("nobody@example.com", QuotesApiFactory.TestPassword);
        var wrongPassword = await Login(QuotesApiFactory.TestEmail, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var unknownBody = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();
        var wrongBody = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Invalid email or password.", unknownBody!.Title);
        Assert.Equal(wrongBody!.Title, unknownBody.Title);
    }

    [Fact]
    public async Task Login_MissingFields_Returns400()
    {
        var response = await Login("", "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Password_IsStoredAsBCryptHash_NotPlainText()
    {
        await using var db = _factory.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Email == QuotesApiFactory.TestEmail);

        Assert.NotEqual(QuotesApiFactory.TestPassword, user.PasswordHash);
        Assert.DoesNotContain(QuotesApiFactory.TestPassword, user.PasswordHash);
        Assert.StartsWith("$2", user.PasswordHash); // BCrypt identifier ($2a/$2b/$2y)
        Assert.Equal(60, user.PasswordHash.Length);
        Assert.True(BCrypt.Net.BCrypt.Verify(QuotesApiFactory.TestPassword, user.PasswordHash));
    }

    [Fact]
    public async Task Seeder_IsIdempotent_DoesNotCreateDuplicateUsers()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var created = await DevelopmentUserSeeder.SeedAsync(
                users, QuotesApiFactory.TestEmail, "a-different-password", CancellationToken.None);
            Assert.False(created);
        }

        await using var db = _factory.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Email == QuotesApiFactory.TestEmail);
        Assert.True(BCrypt.Net.BCrypt.Verify(QuotesApiFactory.TestPassword, user.PasswordHash));
    }

    private Task<HttpResponseMessage> Login(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

    private static async Task<LoginResponse> ReadLogin(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }
}

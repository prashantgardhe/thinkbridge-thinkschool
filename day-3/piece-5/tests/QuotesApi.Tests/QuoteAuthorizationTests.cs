using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>GET stays public; POST and DELETE on /api/quotes require a valid bearer token.</summary>
public sealed class QuoteAuthorizationTests : IClassFixture<QuotesApiFactory>
{
    private readonly QuotesApiFactory _factory;
    private readonly HttpClient _anonymous;

    public QuoteAuthorizationTests(QuotesApiFactory factory)
    {
        _factory = factory;
        _anonymous = factory.CreateClient();
    }

    // ----- Public endpoints -----

    [Fact]
    public async Task GetQuotes_WithoutToken_Returns200()
    {
        var response = await _anonymous.GetAsync("/api/quotes");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetQuoteById_WithoutToken_Returns200()
    {
        var id = await SeedQuoteAsync();

        var response = await _anonymous.GetAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ----- Protected endpoints, no token -----

    [Fact]
    public async Task PostQuote_WithoutToken_Returns401WithBearerChallenge()
    {
        var response = await _anonymous.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task DeleteQuote_WithoutToken_Returns401AndQuoteIsNotDeleted()
    {
        var id = await SeedQuoteAsync();

        var response = await _anonymous.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await using var db = _factory.CreateDbContext();
        Assert.False((await db.Quotes.SingleAsync(q => q.Id == id)).IsDeleted);
    }

    // ----- Protected endpoints, valid token from /api/auth/login -----

    [Fact]
    public async Task PostQuote_WithValidToken_Returns201()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WithValidToken_OwnQuote_Returns204()
    {
        var owner = await _factory.SeedUserAsync();
        var id = await SeedQuoteAsync($"local:{owner.Id}");
        using var client = await _factory.CreateAuthenticatedClientAsync();

        var response = await client.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    // ----- Invalid tokens -----

    [Fact]
    public async Task PostQuote_WithExpiredToken_Returns401()
    {
        var response = await PostWithToken(await CreateExpiredTokenAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PostQuote_WithExpiredToken_WwwAuthenticateSaysInvalidTokenExpired()
    {
        var response = await PostWithToken(await CreateExpiredTokenAsync());

        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.Scheme);
        Assert.Contains("error=\"invalid_token\"", challenge.Parameter);
        Assert.Contains("error_description=\"The token expired at", challenge.Parameter);
    }

    [Fact]
    public async Task PostQuote_WithTokenSignedByAnotherKey_Returns401InvalidToken()
    {
        var user = await _factory.SeedUserAsync();
        var forger = new JwtTokenService(new JwtOptions
        {
            Issuer = "QuotesApi",
            Audience = "QuotesApi.Clients",
            SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }, new SystemClock());

        var response = await PostWithToken(forger.CreateAccessToken(user).Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("error=\"invalid_token\"", Assert.Single(response.Headers.WwwAuthenticate).Parameter);
    }

    // ----- Helpers -----

    /// <summary>A token signed by the app's real key, issued 16 minutes ago, so it expired 1 minute ago.</summary>
    private async Task<string> CreateExpiredTokenAsync()
    {
        var user = await _factory.SeedUserAsync();
        var tokens = _factory.Services.GetRequiredService<JwtTokenService>();
        return tokens.CreateAccessToken(user, DateTime.UtcNow.AddMinutes(-16)).Token;
    }

    private async Task<HttpResponseMessage> PostWithToken(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(NewQuote())
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _anonymous.SendAsync(request);
    }

    /// <summary>Inserts a quote directly; by default owned by a user who isn't the test user.</summary>
    private async Task<int> SeedQuoteAsync(string ownerId = "local:999999")
    {
        await using var db = _factory.CreateDbContext();
        var quote = Quote.Create("Seneca", "We suffer more often in imagination than in reality.", ownerId).Value!;
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        return quote.Id;
    }

    private static CreateQuoteRequest NewQuote() =>
        new("Epictetus", "It's not what happens to you, but how you react to it that matters.");
}

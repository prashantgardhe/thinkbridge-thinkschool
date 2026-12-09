using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 acceptance: the five scenarios the API must get right, end to end through the real
/// pipeline, with both token kinds (the API's own JWT and an Entra ID JWT) on both mutating
/// quote endpoints. Test names start with the scenario number:
///   S1 anonymous → 401 · S2 authenticated, wrong policy → 403 · S3 authenticated, right policy → 2xx
///   S4 expired token → 401 · S5 revoked refresh chain → 401
/// </summary>
public sealed class Day3AuthAcceptanceTests : IClassFixture<EntraIdApiFactory>
{
    private const string OtherEntraUser = "abababab-cdcd-efef-0101-232323232323";

    private readonly EntraIdApiFactory _factory;

    public Day3AuthAcceptanceTests(EntraIdApiFactory factory) => _factory = factory;

    public enum Caller { Local, Entra }

    public enum Action { CreateQuote, DeleteQuote }

    public static TheoryData<Action> Actions => new() { Action.CreateQuote, Action.DeleteQuote };

    public static TheoryData<Caller, Action> CallersAndActions => new()
    {
        { Caller.Local, Action.CreateQuote }, { Caller.Local, Action.DeleteQuote },
        { Caller.Entra, Action.CreateQuote }, { Caller.Entra, Action.DeleteQuote }
    };

    // ----- S1: anonymous → 401 -----

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task S1_Anonymous_Returns401WithBearerChallenge_AndChangesNothing(Action action)
    {
        var quoteId = await CreateQuoteAsLocalUserAsync();
        var quotesBefore = await CountQuotesAsync();

        var response = await SendAsync(action, quoteId, token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(quotesBefore, await CountQuotesAsync());
    }

    [Theory]
    [InlineData("Bearer")]                       // scheme with no token
    [InlineData("Bearer not-a-jwt")]             // garbage
    [InlineData("Basic dXNlcjpwYXNz")]           // wrong scheme
    public async Task S1_MalformedAuthorizationHeader_Returns401(string header)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", header);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ----- S2: authenticated, wrong policy → 403 -----

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task S2_EntraUserWithoutQuotesWriteScope_Returns403(Action action)
    {
        // The quote belongs to this same Entra user, so only the missing scope can cause the 403.
        var quoteId = await CreateQuoteAsync(_factory.CreateEntraToken());
        var readOnlyToken = _factory.CreateEntraToken(scopes: "access_as_user");

        var response = await SendAsync(action, quoteId, readOnlyToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await IsDeletedAsync(quoteId));
    }

    [Theory]
    [InlineData(Caller.Local)]
    [InlineData(Caller.Entra)]
    public async Task S2_DeletingSomeoneElsesQuote_Returns403_AndQuoteIsKept(Caller caller)
    {
        // Has quotes.write, so it passes the scope check; fails only the ownership requirement.
        var quoteId = await CreateQuoteAsLocalUserAsync(); // owned by the local test user
        var intruder = caller == Caller.Local
            ? (await _factory.LoginAsync(QuotesApiFactory.OtherEmail)).AccessToken
            : _factory.CreateEntraToken(objectId: OtherEntraUser);

        var response = await SendAsync(Action.DeleteQuote, quoteId, intruder);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await IsDeletedAsync(quoteId));
    }

    // ----- S3: authenticated, right policy → success -----

    [Theory]
    [MemberData(nameof(CallersAndActions))]
    public async Task S3_RightPolicy_Succeeds(Caller caller, Action action)
    {
        var token = await ValidTokenAsync(caller);
        var ownQuoteId = await CreateQuoteAsync(token);

        var response = await SendAsync(action, ownQuoteId, token);

        // The "200" of the brief, with the precise success code for each verb.
        var expected = action == Action.CreateQuote ? HttpStatusCode.Created : HttpStatusCode.NoContent;
        Assert.Equal(expected, response.StatusCode);
        if (action == Action.DeleteQuote)
            Assert.True(await IsDeletedAsync(ownQuoteId));
    }

    [Theory]
    [InlineData(Caller.Local)]
    [InlineData(Caller.Entra)]
    public async Task S3_Moderator_CanDeleteAnyonesQuote(Caller caller)
    {
        var quoteId = await CreateQuoteAsLocalUserAsync();
        var moderator = caller == Caller.Local
            ? (await _factory.LoginAsync(QuotesApiFactory.ModeratorEmail)).AccessToken
            : _factory.CreateEntraToken(objectId: OtherEntraUser, roles: Roles.QuotesAdmin);

        var response = await SendAsync(Action.DeleteQuote, quoteId, moderator);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData(Caller.Local)]
    [InlineData(Caller.Entra)]
    public async Task S3_AuthenticatedCaller_CanReadWhoTheyAre(Caller caller)
    {
        using var client = ClientWith(await ValidTokenAsync(caller));

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(caller == Caller.Local ? AuthSchemes.LocalJwt : AuthSchemes.EntraId, me!.Scheme);
    }

    // ----- S4: expired token → 401 -----

    [Theory]
    [MemberData(nameof(CallersAndActions))]
    public async Task S4_ExpiredToken_Returns401InvalidToken(Caller caller, Action action)
    {
        var quoteId = await CreateQuoteAsLocalUserAsync();
        var expired = caller == Caller.Local
            ? await ExpiredLocalTokenAsync()
            // Beyond the Entra scheme's default 5-minute clock skew.
            : _factory.CreateEntraToken(expiresUtc: DateTime.UtcNow.AddMinutes(-30));

        var response = await SendAsync(action, quoteId, expired);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Contains("error=\"invalid_token\"", challenge.Parameter);
        Assert.False(await IsDeletedAsync(quoteId));
    }

    [Fact]
    public async Task S4_LocalToken_OneSecondPastExpiry_IsRejected_NoClockSkew()
    {
        var user = await _factory.SeedUserAsync();
        var jwt = _factory.Services.GetRequiredService<JwtOptions>();
        var tokens = _factory.Services.GetRequiredService<JwtTokenService>();
        var issuedAt = DateTime.UtcNow.AddMinutes(-jwt.AccessTokenMinutes).AddSeconds(-1);

        var response = await SendAsync(Action.CreateQuote, 0, tokens.CreateAccessToken(user, issuedAt).Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ----- S5: revoked refresh chain → 401 -----

    [Fact]
    public async Task S5_ReusedRefreshToken_RevokesTheWholeChain_EveryTokenInItReturns401()
    {
        var login = await _factory.LoginAsync();             // r1
        var second = await RefreshOkAsync(login.RefreshToken); // r1 → r2
        var third = await RefreshOkAsync(second.RefreshToken); // r2 → r3 (the legitimate client's token)

        var replay = await RefreshAsync(login.RefreshToken);   // r1 replayed by an attacker: reuse

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        foreach (var token in new[] { login.RefreshToken, second.RefreshToken, third.RefreshToken })
            Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).StatusCode);
    }

    [Fact]
    public async Task S5_AfterChainRevoked_NoNewAccessTokenCanBeObtained_AndNewLoginStillWorks()
    {
        var login = await _factory.LoginAsync();
        var rotated = await RefreshOkAsync(login.RefreshToken);
        await RefreshAsync(login.RefreshToken); // reuse → chain revoked

        var attempt = await RefreshAsync(rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        Assert.DoesNotContain("access_token", await attempt.Content.ReadAsStringAsync());

        // Revocation is per session (token family), not a lockout: signing in again starts a new chain.
        var fresh = await _factory.LoginAsync();
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(fresh.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task S5_LogoutRevokesTheChain_RefreshReturns401()
    {
        var login = await _factory.LoginAsync();
        var current = await RefreshOkAsync(login.RefreshToken);

        using var client = _factory.CreateClient();
        var logout = await client.PostAsJsonAsync("/api/auth/logout", new RefreshTokenRequest(current.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(current.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(login.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task S5_AccessTokenFromARevokedChain_Returns401_BeforeItExpires()
    {
        var login = await _factory.LoginAsync();
        var rotated = await RefreshOkAsync(login.RefreshToken);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Action.CreateQuote, 0, rotated.AccessToken)).StatusCode);

        await RefreshAsync(login.RefreshToken); // reuse → chain revoked

        // Both access tokens of the chain are still within their 15 minutes, and both are now dead.
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(Action.CreateQuote, 0, login.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(Action.CreateQuote, 0, rotated.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task S5_Logout_KillsThatSessionsAccessToken_ButNotTheUsersOtherSessions()
    {
        var phone = await _factory.LoginAsync();
        var laptop = await _factory.LoginAsync(); // same user, separate session (token family)

        using var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/logout", new RefreshTokenRequest(phone.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(Action.CreateQuote, 0, phone.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Action.CreateQuote, 0, laptop.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task S5_RevokedChain_IsRecordedInTheDatabase()
    {
        var login = await _factory.LoginAsync();
        var rotated = await RefreshOkAsync(login.RefreshToken);
        await RefreshAsync(login.RefreshToken); // reuse

        await using var db = _factory.CreateDbContext();
        var hash = RefreshTokenService.Hash(rotated.RefreshToken);
        var familyId = (await db.RefreshTokens.SingleAsync(t => t.TokenHash == hash)).FamilyId;
        var chain = await db.RefreshTokens.Where(t => t.FamilyId == familyId).ToListAsync();

        Assert.Equal(2, chain.Count);
        Assert.All(chain, t => Assert.NotNull(t.RevokedAt));
    }

    // ----- Helpers -----

    private async Task<string> ValidTokenAsync(Caller caller) =>
        caller == Caller.Local ? (await _factory.LoginAsync()).AccessToken : _factory.CreateEntraToken();

    private async Task<string> ExpiredLocalTokenAsync()
    {
        var user = await _factory.SeedUserAsync();
        var tokens = _factory.Services.GetRequiredService<JwtTokenService>();
        return tokens.CreateAccessToken(user, DateTime.UtcNow.AddHours(-2)).Token;
    }

    private async Task<HttpResponseMessage> SendAsync(Action action, int quoteId, string? token)
    {
        using var client = token is null ? _factory.CreateClient() : ClientWith(token);
        return action == Action.CreateQuote
            ? await client.PostAsJsonAsync("/api/quotes", NewQuote())
            : await client.DeleteAsync($"/api/quotes/{quoteId}");
    }

    private HttpClient ClientWith(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<int> CreateQuoteAsLocalUserAsync() =>
        await CreateQuoteAsync((await _factory.LoginAsync()).AccessToken);

    private async Task<int> CreateQuoteAsync(string token)
    {
        using var client = ClientWith(token);
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    private async Task<HttpResponseMessage> RefreshAsync(string refreshToken)
    {
        using var client = _factory.CreateClient();
        return await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(refreshToken));
    }

    private async Task<LoginResponse> RefreshOkAsync(string refreshToken)
    {
        var response = await RefreshAsync(refreshToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private async Task<int> CountQuotesAsync()
    {
        await using var db = _factory.CreateDbContext();
        return await db.Quotes.IgnoreQueryFilters().CountAsync();
    }

    private async Task<bool> IsDeletedAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        return (await db.Quotes.IgnoreQueryFilters().SingleAsync(q => q.Id == id)).IsDeleted;
    }

    private static CreateQuoteRequest NewQuote() =>
        new("Seneca", "We suffer more often in imagination than in reality.");
}

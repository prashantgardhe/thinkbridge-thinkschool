using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

// Refresh-token storage, rotation, logout, reuse detection and concurrent refresh.
// Each test logs in for its own token family, so tests sharing the fixture never interfere.
public sealed class RefreshTokenTests : IClassFixture<QuotesApiFactory>
{
    private const int ReuseDetectedEventId = 4001;

    private readonly QuotesApiFactory _factory;
    private readonly HttpClient _client;

    public RefreshTokenTests(QuotesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Login_StoresOnlyTheHashOfTheRefreshToken_WithSevenDayExpiry()
    {
        var before = DateTime.UtcNow;
        var login = await _factory.LoginAsync();

        await using var db = _factory.CreateDbContext();
        var stored = await FindAsync(db, login.RefreshToken);

        Assert.NotNull(stored);
        Assert.Equal(RefreshToken.HashLength, stored.TokenHash.Length);
        Assert.False(await db.RefreshTokens.AnyAsync(t => t.TokenHash == login.RefreshToken)); // raw never stored
        Assert.InRange(stored.ExpiresAt, before.AddDays(7), DateTime.UtcNow.AddDays(7));
        Assert.Null(stored.RevokedAt);
        Assert.Null(stored.ReplacedByTokenHash);
        Assert.NotEqual(Guid.Empty, stored.FamilyId);
    }

    [Fact]
    public async Task Refresh_ValidToken_ReturnsNewPairAndRotatesWithinTheFamily()
    {
        var login = await _factory.LoginAsync();

        var response = await Refresh(login.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        Assert.NotEqual(login.AccessToken, refreshed.AccessToken);
        Assert.Equal(900, refreshed.ExpiresIn);

        await using var db = _factory.CreateDbContext();
        var oldRow = (await FindAsync(db, login.RefreshToken))!;
        var newRow = (await FindAsync(db, refreshed.RefreshToken))!;
        Assert.NotNull(oldRow.RevokedAt);
        Assert.Equal(RefreshTokenService.Hash(refreshed.RefreshToken), oldRow.ReplacedByTokenHash);
        Assert.Equal(oldRow.FamilyId, newRow.FamilyId);
        Assert.Null(newRow.RevokedAt);
    }

    [Fact]
    public async Task AccessTokenFromRefresh_IsAcceptedByProtectedEndpoint()
    {
        var login = await _factory.LoginAsync();
        var refreshed = await RefreshOk(login.RefreshToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(new CreateQuoteRequest("Seneca", "Begin at once to live."))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_OldTokenAfterRotation_Returns401()
    {
        var login = await _factory.LoginAsync();
        await RefreshOk(login.RefreshToken);

        var reused = await Refresh(login.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
    }

    [Fact]
    public async Task Refresh_ExpiredToken_Returns401_WithoutRevokingTheFamily()
    {
        var user = await _factory.SeedUserAsync();
        var rawToken = JwtTokenService.CreateRefreshToken();
        var familyId = Guid.NewGuid();
        await using (var db = _factory.CreateDbContext())
        {
            db.RefreshTokens.Add(new RefreshToken(user.Id, RefreshTokenService.Hash(rawToken), familyId,
                createdAt: DateTime.UtcNow.AddDays(-8), expiresAt: DateTime.UtcNow.AddDays(-1)));
            await db.SaveChangesAsync();
        }

        var response = await Refresh(rawToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await using var verify = _factory.CreateDbContext();
        Assert.Null((await FindAsync(verify, rawToken))!.RevokedAt); // expired, not a reuse
        Assert.DoesNotContain(ReuseEvents(), e => e.Message.Contains(familyId.ToString()));
    }

    [Fact]
    public async Task Refresh_UnknownToken_Returns401()
    {
        var response = await Refresh(JwtTokenService.CreateRefreshToken());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_MissingToken_Returns400()
    {
        var response = await Refresh("");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheToken_SoItCannotBeUsedAgain()
    {
        var login = await _factory.LoginAsync();

        var logout = await Logout(login.RefreshToken);
        var refresh = await Refresh(login.RefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        await using var db = _factory.CreateDbContext();
        var row = (await FindAsync(db, login.RefreshToken))!;
        Assert.NotNull(row.RevokedAt);
        Assert.Null(row.ReplacedByTokenHash); // logout, not rotation
        Assert.DoesNotContain(ReuseEvents(), e => e.Message.Contains(row.FamilyId.ToString()));
    }

    [Fact]
    public async Task Logout_WithOlderRotatedToken_StillEndsTheSession()
    {
        var login = await _factory.LoginAsync();              // t1
        var current = await RefreshOk(login.RefreshToken);    // t1 -> t2 (session now on t2)

        var logout = await Logout(login.RefreshToken);        // client logs out with the stale t1
        var refresh = await Refresh(current.RefreshToken);    // t2 must be dead too

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        await using var db = _factory.CreateDbContext();
        var familyId = (await FindAsync(db, login.RefreshToken))!.FamilyId;
        var family = await db.RefreshTokens.Where(t => t.FamilyId == familyId).ToListAsync();
        Assert.All(family, t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task Logout_UnknownToken_Returns204()
    {
        var response = await Logout(JwtTokenService.CreateRefreshToken());

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Reuse_ReplacedTokenPresentedAgain_RevokesEntireFamily_AndLogsSecurityEvent()
    {
        var login = await _factory.LoginAsync();          // t1
        var second = await RefreshOk(login.RefreshToken);  // t1 -> t2
        var third = await RefreshOk(second.RefreshToken);  // t2 -> t3 (the legitimate, current token)

        var attacker = await Refresh(login.RefreshToken);  // t1 replayed: leaked token
        var victim = await Refresh(third.RefreshToken);    // current token is now dead too

        Assert.Equal(HttpStatusCode.Unauthorized, attacker.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, victim.StatusCode);

        await using var db = _factory.CreateDbContext();
        var familyId = (await FindAsync(db, login.RefreshToken))!.FamilyId;
        var family = await db.RefreshTokens.Where(t => t.FamilyId == familyId).ToListAsync();
        Assert.Equal(3, family.Count);
        Assert.All(family, t => Assert.NotNull(t.RevokedAt));

        var securityEvent = Assert.Single(ReuseEvents(), e => e.Message.Contains(familyId.ToString()));
        Assert.Equal(LogLevel.Warning, securityEvent.Level);

        // No raw refresh token, nor its hash, ever reaches the logs.
        string[] secrets =
        [
            login.RefreshToken, second.RefreshToken, third.RefreshToken,
            RefreshTokenService.Hash(login.RefreshToken), RefreshTokenService.Hash(third.RefreshToken)
        ];
        Assert.DoesNotContain(_factory.LogSink.Entries, e => secrets.Any(s => e.Message.Contains(s)));
    }

    [Fact]
    public async Task ConcurrentRefresh_SameToken_ExactlyOneSucceeds_AndTheRestCountAsReuse()
    {
        var login = await _factory.LoginAsync();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => Refresh(login.RefreshToken)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));

        // The losers presented an already-rotated token, so the whole family is revoked,
        // including the winner's new token (decision D4: strict rotation).
        var winner = await responses.Single(r => r.IsSuccessStatusCode)
            .Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(winner!.RefreshToken)).StatusCode);

        await using var db = _factory.CreateDbContext();
        var familyId = (await FindAsync(db, login.RefreshToken))!.FamilyId;
        var family = await db.RefreshTokens.Where(t => t.FamilyId == familyId).ToListAsync();
        Assert.Equal(2, family.Count); // exactly one rotation happened
        Assert.All(family, t => Assert.NotNull(t.RevokedAt));
    }

    private Task<HttpResponseMessage> Refresh(string refreshToken) =>
        _client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(refreshToken));

    private Task<HttpResponseMessage> Logout(string refreshToken) =>
        _client.PostAsJsonAsync("/api/auth/logout", new RefreshTokenRequest(refreshToken));

    private async Task<LoginResponse> RefreshOk(string refreshToken)
    {
        var response = await Refresh(refreshToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private IEnumerable<LogEntry> ReuseEvents() =>
        _factory.LogSink.Entries.Where(e => e.EventId.Id == ReuseDetectedEventId);

    private static Task<RefreshToken?> FindAsync(QuotesApi.Infrastructure.QuotesDbContext db, string rawToken)
    {
        var hash = RefreshTokenService.Hash(rawToken);
        return db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash);
    }
}

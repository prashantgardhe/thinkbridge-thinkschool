using Microsoft.IdentityModel.JsonWebTokens;
using Quotes.Tests.Unit.Fakes;
using QuotesApi.Auth;
using QuotesApi.Domain;

namespace Quotes.Tests.Unit.Auth;

public sealed class JwtTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CreateAccessToken_FakeClock_StampsIssuedAtAndExpiryFromTheClock()
    {
        // Arrange
        var options = Options(accessTokenMinutes: 15);
        var service = new JwtTokenService(options, new FakeClock(Now));
        var user = new User("user@example.com", "hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebToken(token.Token);
        jwt.IssuedAt.Should().Be(Now);
        jwt.ValidFrom.Should().Be(Now);
        jwt.ValidTo.Should().Be(Now.AddMinutes(15));
        token.ExpiresInSeconds.Should().Be(15 * 60);
    }

    [Fact]
    public void CreateAccessToken_ClockMovedForward_NewTokenUsesTheNewTime()
    {
        // Arrange
        var clock = new FakeClock(Now);
        var service = new JwtTokenService(Options(), clock);
        var user = new User("user@example.com", "hash");
        clock.Advance(TimeSpan.FromHours(3));

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        new JsonWebToken(token.Token).IssuedAt.Should().Be(Now.AddHours(3));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CreateAccessToken_WithOrWithoutSession_AddsSidOnlyWhenGiven(bool withSession)
    {
        // Arrange
        var service = new JwtTokenService(Options(), new FakeClock(Now));
        var user = new User("user@example.com", "hash");
        Guid? sessionId = withSession ? Guid.NewGuid() : null;

        // Act
        var token = service.CreateAccessToken(user, sessionId);

        // Assert
        var jwt = new JsonWebToken(token.Token);
        jwt.TryGetClaim(JwtTokenService.SessionIdClaim, out var sid).Should().Be(withSession);
        if (withSession)
            sid.Value.Should().Be(sessionId.ToString());
    }

    [Theory]
    [InlineData("admin@example.com", true)]
    [InlineData("user@example.com", false)]
    public void CreateAccessToken_AdminOrNot_AddsModeratorRoleOnlyForAdmins(string email, bool expectRole)
    {
        // Arrange
        var options = Options(adminEmails: ["Admin@Example.com"]);
        var service = new JwtTokenService(options, new FakeClock(Now));
        var user = new User(email, "hash");

        // Act
        var token = service.CreateAccessToken(user);

        // Assert
        var jwt = new JsonWebToken(token.Token);
        jwt.Claims.Any(c => c.Type == Roles.ClaimType && c.Value == Roles.QuotesAdmin).Should().Be(expectRole);
        jwt.Claims.Should().Contain(c => c.Type == Scopes.ClaimType && c.Value == Scopes.QuotesWrite);
    }

    private static JwtOptions Options(int accessTokenMinutes = 15, string[]? adminEmails = null) => new()
    {
        Issuer = "QuotesApi",
        Audience = "QuotesApi.Clients",
        SigningKey = Convert.ToBase64String(new byte[32]),
        AccessTokenMinutes = accessTokenMinutes,
        AdminEmails = adminEmails ?? []
    };
}

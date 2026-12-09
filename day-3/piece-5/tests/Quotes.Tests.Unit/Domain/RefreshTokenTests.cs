using QuotesApi.Domain;

namespace Quotes.Tests.Unit.Domain;

/// <summary>The reuse-detection rule, as pure logic: no database, no clock, times passed in.</summary>
public sealed class RefreshTokenTests
{
    private static readonly DateTime Created = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Expires = Created.AddDays(7);

    [Fact]
    public void CheckUsable_FreshTokenBeforeExpiry_ReturnsUsable()
    {
        // Arrange
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);

        // Act
        var status = token.CheckUsable(Created.AddDays(1));

        // Assert
        status.Should().Be(RefreshTokenStatus.Usable);
    }

    [Fact]
    public void CheckUsable_RotatedTokenPresentedAgain_ReturnsReused()
    {
        // Arrange
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);
        token.Revoke(Created.AddHours(1), replacedByTokenHash: "hash-2");

        // Act
        var status = token.CheckUsable(Created.AddHours(2));

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused);
    }

    [Fact]
    public void CheckUsable_RotatedTokenPresentedAfterExpiry_StillReturnsReused()
    {
        // Arrange: a leaked token is a leak even when it turns up late
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);
        token.Revoke(Created.AddHours(1), replacedByTokenHash: "hash-2");

        // Act
        var status = token.CheckUsable(Expires.AddDays(30));

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused);
    }

    [Fact]
    public void CheckUsable_RevokedByLogout_ReturnsRevoked()
    {
        // Arrange
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);
        token.Revoke(Created.AddHours(1)); // no replacement: logout, not rotation

        // Act
        var status = token.CheckUsable(Created.AddHours(2));

        // Assert
        status.Should().Be(RefreshTokenStatus.Revoked);
    }

    [Theory]
    [InlineData(0)]     // exactly at expiry counts as expired
    [InlineData(1)]
    [InlineData(86400)]
    public void CheckUsable_AtOrAfterExpiry_ReturnsExpired(int secondsAfterExpiry)
    {
        // Arrange
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);

        // Act
        var status = token.CheckUsable(Expires.AddSeconds(secondsAfterExpiry));

        // Assert
        status.Should().Be(RefreshTokenStatus.Expired);
    }

    [Fact]
    public void Revoke_CalledTwice_KeepsTheFirstRevocation()
    {
        // Arrange
        var token = new RefreshToken(1, "hash-1", Guid.NewGuid(), Created, Expires);
        var firstRevocation = Created.AddHours(1);
        token.Revoke(firstRevocation, replacedByTokenHash: "hash-2");

        // Act
        token.Revoke(Created.AddHours(5), replacedByTokenHash: "hash-3");

        // Assert
        token.RevokedAt.Should().Be(firstRevocation);
        token.ReplacedByTokenHash.Should().Be("hash-2");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Quotes.Tests.Unit.Fakes;
using QuotesApi.Auth;
using QuotesApi.Domain;

namespace Quotes.Tests.Unit.Auth;

public sealed class RefreshTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
    private const int ReuseDetectedEventId = 4001;

    [Fact]
    public async Task IssueAsync_NewLogin_StoresHashOnlyWithExpiryFromTheClock()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();

        // Act
        var issued = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));

        // Assert
        await using var check = database.NewContext();
        var stored = await check.RefreshTokens.SingleAsync();
        stored.TokenHash.Should().Be(RefreshTokenService.Hash(issued.RefreshToken)).And.NotBe(issued.RefreshToken);
        stored.CreatedAt.Should().Be(Now);
        stored.ExpiresAt.Should().Be(Now.AddDays(7));
        stored.FamilyId.Should().Be(issued.SessionId);
    }

    [Fact]
    public async Task RotateAsync_UsableToken_ReturnsNewTokenInTheSameFamily()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var issued = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));
        clock.Advance(TimeSpan.FromHours(1));

        // Act
        var rotated = await AsRequest(database, clock, logger, s => s.RotateAsync(issued.RefreshToken, default));

        // Assert
        rotated.Should().NotBeNull();
        rotated!.RefreshToken.Should().NotBe(issued.RefreshToken);
        rotated.SessionId.Should().Be(issued.SessionId);
        rotated.User.Id.Should().Be(userId);
    }

    [Fact]
    public async Task RotateAsync_TokenPastExpiry_ReturnsNullWithoutRevokingTheFamily()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var issued = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));
        clock.Advance(TimeSpan.FromDays(8)); // refresh tokens live 7 days

        // Act
        var rotated = await AsRequest(database, clock, logger, s => s.RotateAsync(issued.RefreshToken, default));

        // Assert
        rotated.Should().BeNull();
        await using var check = database.NewContext();
        (await check.RefreshTokens.SingleAsync()).RevokedAt.Should().BeNull("expiry is not a security event");
        logger.Entries.Should().NotContain(e => e.EventId.Id == ReuseDetectedEventId);
    }

    [Fact]
    public async Task RotateAsync_ReplayedRotatedToken_RevokesWholeFamilyAndLogsSecurityWarning()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var first = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));            // r1
        clock.Advance(TimeSpan.FromMinutes(10));
        var second = await AsRequest(database, clock, logger, s => s.RotateAsync(first.RefreshToken, default)); // r1 -> r2
        clock.Advance(TimeSpan.FromMinutes(10));
        var replayTime = clock.UtcNow;

        // Act: r1 presented again
        var replay = await AsRequest(database, clock, logger, s => s.RotateAsync(first.RefreshToken, default));

        // Assert
        replay.Should().BeNull();
        await using var check = database.NewContext();
        var family = await check.RefreshTokens.Where(t => t.FamilyId == first.SessionId).ToListAsync();
        family.Should().HaveCount(2).And.OnlyContain(t => t.RevokedAt != null);
        family.Single(t => t.ReplacedByTokenHash == null).RevokedAt.Should().Be(replayTime, "r2 is revoked by the reuse");
        logger.Entries.Should().ContainSingle(e => e.EventId.Id == ReuseDetectedEventId)
            .Which.Level.Should().Be(LogLevel.Warning);
        logger.Entries.Should().NotContain(e =>
            e.Message.Contains(first.RefreshToken) || e.Message.Contains(second!.RefreshToken));
    }

    [Fact]
    public async Task RotateAsync_NewestTokenAfterReuseWasDetected_ReturnsNull()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var first = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));
        var second = await AsRequest(database, clock, logger, s => s.RotateAsync(first.RefreshToken, default));
        await AsRequest(database, clock, logger, s => s.RotateAsync(first.RefreshToken, default)); // reuse detected

        // Act: the legitimate client's current token
        var rotated = await AsRequest(database, clock, logger, s => s.RotateAsync(second!.RefreshToken, default));

        // Assert
        rotated.Should().BeNull();
    }

    [Fact]
    public async Task RotateAsync_UnknownToken_ReturnsNull()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var unknown = JwtTokenService.CreateRefreshToken();

        // Act
        var rotated = await AsRequest(database, clock, logger, s => s.RotateAsync(unknown, default));

        // Assert
        rotated.Should().BeNull();
    }

    [Fact]
    public async Task RevokeAsync_Logout_EndsTheSessionWithoutASecurityWarning()
    {
        // Arrange
        using var database = new InMemoryDatabase();
        var userId = await AddUserAsync(database);
        var clock = new FakeClock(Now);
        var logger = new ListLogger<RefreshTokenService>();
        var issued = await AsRequest(database, clock, logger, s => s.IssueAsync(userId, default));

        // Act
        await AsRequest(database, clock, logger, async s => { await s.RevokeAsync(issued.RefreshToken, default); return 0; });

        // Assert
        (await AsRequest(database, clock, logger, s => s.IsSessionActiveAsync(issued.SessionId, default))).Should().BeFalse();
        (await AsRequest(database, clock, logger, s => s.RotateAsync(issued.RefreshToken, default))).Should().BeNull();
        logger.Entries.Should().NotContain(e => e.EventId.Id == ReuseDetectedEventId);
    }

    /// <summary>One service call with its own DbContext, like one HTTP request in the API.</summary>
    private static async Task<T> AsRequest<T>(
        InMemoryDatabase database, IClock clock, ILogger<RefreshTokenService> logger,
        Func<RefreshTokenService, Task<T>> call)
    {
        await using var db = database.NewContext();
        var options = new JwtOptions
        {
            Issuer = "QuotesApi",
            Audience = "QuotesApi.Clients",
            SigningKey = Convert.ToBase64String(new byte[32]),
            RefreshTokenDays = 7
        };
        return await call(new RefreshTokenService(db, options, clock, logger));
    }

    private static async Task<int> AddUserAsync(InMemoryDatabase database)
    {
        await using var db = database.NewContext();
        var user = new User("user@example.com", "not-a-real-bcrypt-hash");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }
}

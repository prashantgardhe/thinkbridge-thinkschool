namespace QuotesApi.Domain;

public sealed class RefreshToken
{
    public const int HashLength = 64; // SHA-256 as lowercase hex

    // Used by EF Core to materialize rows.
    private RefreshToken() { }

    public RefreshToken(int userId, string tokenHash, Guid familyId, DateTime createdAt, DateTime expiresAt)
    {
        UserId = userId;
        TokenHash = tokenHash;
        FamilyId = familyId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public int Id { get; private set; }

    public int UserId { get; private init; }

    public string TokenHash { get; private init; } = string.Empty;

    public Guid FamilyId { get; private init; }

    public DateTime CreatedAt { get; private init; }

    public DateTime ExpiresAt { get; private init; }

    public DateTime? RevokedAt { get; private set; }

    /// <summary>Hash of the token that replaced this one during rotation; null if never rotated.</summary>
    public string? ReplacedByTokenHash { get; private set; }

    public bool WasReplaced => ReplacedByTokenHash is not null;

    public bool IsExpired(DateTime now) => now >= ExpiresAt;

    public bool IsActive(DateTime now) => RevokedAt is null && !IsExpired(now);

    /// <summary>Revokes the token; pass the new token's hash when revoking because of rotation.</summary>
    public void Revoke(DateTime now, string? replacedByTokenHash = null)
    {
        RevokedAt ??= now;
        ReplacedByTokenHash ??= replacedByTokenHash;
    }
}

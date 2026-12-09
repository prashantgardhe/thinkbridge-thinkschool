using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Domain;

namespace QuotesApi.Auth;

public sealed record AccessToken(string Token, int ExpiresInSeconds);

/// <summary>Mints the API's own tokens: HS256-signed JWT access tokens and opaque refresh tokens.</summary>
public sealed class JwtTokenService
{
    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly SigningCredentials _signingCredentials;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(JwtOptions options, IClock clock)
    {
        _options = options;
        _clock = clock;
        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(options.SigningKeyBytes),
            SecurityAlgorithms.HmacSha256);
    }

    /// <summary>Claim holding the refresh-token family (session) the access token belongs to.</summary>
    public const string SessionIdClaim = "sid";

    public AccessToken CreateAccessToken(User user, Guid? sessionId = null) =>
        CreateAccessToken(user, _clock.UtcNow, sessionId);

    /// <summary>Overload with an explicit issue time; tests use it to mint already-expired tokens.</summary>
    public AccessToken CreateAccessToken(User user, DateTime issuedAtUtc, Guid? sessionId = null)
    {
        var lifetime = TimeSpan.FromMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (sessionId is not null)
            claims.Add(new Claim(SessionIdClaim, sessionId.Value.ToString()));
        // Every local user is an internal caller allowed to write quotes. OAuth style: scopes go in one
        // space-separated "scope" claim (ScopeClaims splits it on the way in).
        claims.Add(new Claim(Scopes.ClaimType, Scopes.QuotesWrite));
        if (_options.IsAdmin(user.Email))
            claims.Add(new Claim(Roles.ClaimType, Roles.QuotesAdmin));

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAtUtc,
            NotBefore = issuedAtUtc,
            Expires = issuedAtUtc.Add(lifetime),
            SigningCredentials = _signingCredentials
        });

        return new AccessToken(token, (int)lifetime.TotalSeconds);
    }

    /// <summary>
    /// An opaque, unguessable token (256 bits from the OS CSPRNG). It carries no claims.
    /// RefreshTokenService stores only its SHA-256 hash and handles rotation and revocation.
    /// </summary>
    public static string CreateRefreshToken() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}

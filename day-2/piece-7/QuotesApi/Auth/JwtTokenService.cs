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
    private readonly SigningCredentials _signingCredentials;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(JwtOptions options)
    {
        _options = options;
        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(options.SigningKeyBytes),
            SecurityAlgorithms.HmacSha256);
    }

    public AccessToken CreateAccessToken(User user) => CreateAccessToken(user, DateTime.UtcNow);

    /// <summary>Overload with an explicit issue time; tests use it to mint already-expired tokens.</summary>
    public AccessToken CreateAccessToken(User user, DateTime issuedAtUtc)
    {
        var lifetime = TimeSpan.FromMinutes(_options.AccessTokenMinutes);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            ]),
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

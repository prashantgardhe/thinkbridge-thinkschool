using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// The API with Entra ID enabled for a made-up tenant. Instead of downloading Microsoft's
/// signing keys from the tenant's metadata endpoint, the EntraId scheme is given a test RSA
/// key, so tests can mint "Entra" tokens offline. Everything else (the issuer-based
/// scheme selector, issuer/audience/lifetime/algorithm validation) is production code.
/// </summary>
public sealed class EntraIdApiFactory : QuotesApiFactory
{
    public const string TenantId = "11111111-2222-3333-4444-555555555555";
    public const string ClientId = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    public const string V2Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    public const string V1Issuer = $"https://sts.windows.net/{TenantId}/";
    public const string AppIdUri = $"api://{ClientId}";
    public const string UserObjectId = "99999999-8888-7777-6666-555555555555";
    public const string DefaultScopes = "access_as_user quotes.write";

    private readonly RsaSecurityKey _entraKey = NewRsaKey("entra-test-key");

    protected override void ConfigureTestHost(IWebHostBuilder builder)
    {
        builder.UseSetting("EntraId:TenantId", TenantId);
        builder.UseSetting("EntraId:ClientId", ClientId);
        // Set explicitly so a real Application ID URI in appsettings.json can't leak into tests.
        builder.UseSetting("EntraId:Audience", AppIdUri);

        builder.ConfigureTestServices(services =>
            services.Configure<JwtBearerOptions>(AuthSchemes.EntraId, options =>
            {
                // A static configuration means no HTTP call to login.microsoftonline.com.
                var configuration = new OpenIdConnectConfiguration { Issuer = V2Issuer };
                configuration.SigningKeys.Add(_entraKey);
                options.Configuration = configuration;
            }));
    }

    public static RsaSecurityKey NewRsaKey(string keyId) => new(RSA.Create(2048)) { KeyId = keyId };

    /// <summary>Mints a token shaped like an Entra access token for a signed-in user.</summary>
    public string CreateEntraToken(
        string issuer = V2Issuer,
        string audience = ClientId,
        RsaSecurityKey? signingKey = null,
        DateTime? expiresUtc = null,
        string? scopes = DefaultScopes,
        string objectId = UserObjectId,
        params string[] roles)
    {
        var now = DateTime.UtcNow;
        var expires = expiresUtc ?? now.AddHours(1);
        var notBefore = expires < now ? expires.AddHours(-1) : now.AddMinutes(-1);

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(
                new[]
                {
                    new Claim("sub", "pairwise-subject-for-this-app"),
                    new Claim("oid", objectId),
                    new Claim("tid", TenantId),
                    new Claim("name", "Spa User"),
                    new Claim("preferred_username", "spa.user@contoso.example")
                }
                .Concat(scopes is null ? [] : [new Claim("scp", scopes)])
                .Concat(roles.Select(role => new Claim("roles", role)))),
            IssuedAt = notBefore,
            NotBefore = notBefore,
            Expires = expires,
            SigningCredentials = new SigningCredentials(signingKey ?? _entraKey, SecurityAlgorithms.RsaSha256)
        });
    }

    public HttpClient CreateClientWithToken(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}

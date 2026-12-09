using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Both schemes side by side: the API's own JWT for internal callers and Entra ID tokens
/// for SPA users, chosen per request by the token's issuer.
/// </summary>
public sealed class EntraIdAuthTests : IClassFixture<EntraIdApiFactory>
{
    private readonly EntraIdApiFactory _factory;

    public EntraIdAuthTests(EntraIdApiFactory factory) => _factory = factory;

    // ----- Accepted -----

    [Fact]
    public async Task EntraV2Token_CanCreateQuote_AndIsIdentifiedAsEntra()
    {
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken());

        var created = await client.PostAsJsonAsync("/api/quotes", NewQuote());
        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(AuthSchemes.EntraId, me!.Scheme);
        Assert.Equal(EntraIdApiFactory.V2Issuer, me.Issuer);
        Assert.Equal("99999999-8888-7777-6666-555555555555", me.ObjectId);
        Assert.Equal("spa.user@contoso.example", me.Email);
    }

    [Fact]
    public async Task EntraV1Token_FromAzCli_IsAccepted()
    {
        // az account get-access-token --resource api://<client-id> returns a v1.0 token
        // (issuer sts.windows.net, audience = Application ID URI) unless the manifest asks for v2.
        var token = _factory.CreateEntraToken(
            issuer: EntraIdApiFactory.V1Issuer, audience: EntraIdApiFactory.AppIdUri);
        using var client = _factory.CreateClientWithToken(token);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(AuthSchemes.EntraId, me!.Scheme);
    }

    [Fact]
    public async Task LocalToken_StillWorks_WhenEntraIsEnabled()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();

        var created = await client.PostAsJsonAsync("/api/quotes", NewQuote());
        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(AuthSchemes.LocalJwt, me!.Scheme);
        Assert.Equal(QuotesApiFactory.TestEmail, me.Email);
    }

    // ----- Rejected -----

    [Fact]
    public async Task EntraToken_ForAnotherApi_Returns401()
    {
        var token = _factory.CreateEntraToken(audience: "api://some-other-api");

        await AssertRejectedAsync(token);
    }

    [Fact]
    public async Task EntraToken_SignedWithUnknownKey_Returns401()
    {
        var token = _factory.CreateEntraToken(signingKey: EntraIdApiFactory.NewRsaKey("attacker-key"));

        await AssertRejectedAsync(token);
    }

    [Fact]
    public async Task EntraToken_Expired_Returns401()
    {
        var token = _factory.CreateEntraToken(expiresUtc: DateTime.UtcNow.AddMinutes(-10));

        await AssertRejectedAsync(token);
    }

    [Fact]
    public async Task EntraToken_FromAnotherTenant_Returns401()
    {
        var token = _factory.CreateEntraToken(
            issuer: "https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001/v2.0");

        await AssertRejectedAsync(token);
    }

    [Fact]
    public async Task ForgedIssuer_WithSymmetricKey_Returns401()
    {
        // Claims to be from Entra but is HS256-signed: the selector routes it to the
        // EntraId scheme, which only accepts RS256 signed by Entra's keys.
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = EntraIdApiFactory.V2Issuer,
            Audience = EntraIdApiFactory.ClientId,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256)
        });

        await AssertRejectedAsync(token);
    }

    [Fact]
    public async Task NoToken_Returns401WithBearerChallenge()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    // ----- Scheme selection -----

    [Theory]
    [InlineData(null)]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer not-a-jwt")]
    [InlineData("Bearer eyJhbGciOiJIUzI1NiJ9.!!!.sig")]
    public void SelectScheme_WithoutReadableEntraToken_PicksLocal(string? authorization)
    {
        var context = new DefaultHttpContext();
        if (authorization is not null)
            context.Request.Headers.Authorization = authorization;

        Assert.Equal(AuthSchemes.LocalJwt, AuthSchemes.SelectScheme(context, EntraOptions()));
    }

    [Fact]
    public void SelectScheme_EntraIssuer_PicksEntra()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + _factory.CreateEntraToken();

        Assert.Equal(AuthSchemes.EntraId, AuthSchemes.SelectScheme(context, EntraOptions()));
    }

    [Fact]
    public void SelectScheme_EntraDisabled_AlwaysPicksLocal()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + _factory.CreateEntraToken();

        Assert.Equal(AuthSchemes.LocalJwt, AuthSchemes.SelectScheme(context, entra: null));
    }

    // ----- Configuration -----

    [Fact]
    public void EntraOptions_NotConfigured_IsDisabled()
    {
        Assert.Null(EntraIdOptions.LoadAndValidate(Config()));
    }

    [Fact]
    public void EntraOptions_BuildsAuthorityIssuersAndAudiences()
    {
        var options = EntraOptions();

        Assert.Equal(EntraIdApiFactory.V2Issuer, options.Authority);
        Assert.Equal([EntraIdApiFactory.V2Issuer, EntraIdApiFactory.V1Issuer], options.ValidIssuers);
        Assert.Equal([EntraIdApiFactory.ClientId, EntraIdApiFactory.AppIdUri], options.ValidAudiences);
    }

    [Theory]
    [InlineData("common")]          // multi-tenant: would trust every tenant
    [InlineData("organizations")]
    [InlineData("")]                // ClientId set without TenantId
    public void EntraOptions_InvalidTenant_Throws(string tenant)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            EntraIdOptions.LoadAndValidate(Config(tenant, EntraIdApiFactory.ClientId)));

        Assert.Contains("EntraId:TenantId", error.Message);
    }

    [Fact]
    public void EntraOptions_MissingClientId_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            EntraIdOptions.LoadAndValidate(Config(EntraIdApiFactory.TenantId, clientId: null)));

        Assert.Contains("EntraId:ClientId", error.Message);
    }

    private async Task AssertRejectedAsync(string token)
    {
        using var client = _factory.CreateClientWithToken(token);

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static EntraIdOptions EntraOptions() =>
        EntraIdOptions.LoadAndValidate(Config(EntraIdApiFactory.TenantId, EntraIdApiFactory.ClientId))!;

    private static IConfiguration Config(string? tenantId = null, string? clientId = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EntraId:TenantId"] = tenantId,
                ["EntraId:ClientId"] = clientId
            })
            .Build();

    private static CreateQuoteRequest NewQuote() =>
        new("Epictetus", "It's not what happens to you, but how you react to it that matters.");
}

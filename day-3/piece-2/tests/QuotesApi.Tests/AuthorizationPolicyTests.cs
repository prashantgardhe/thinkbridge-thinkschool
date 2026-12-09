using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;
using Xunit.Abstractions;

namespace QuotesApi.Tests;

// Day 3 Piece 2: authentication says who you are (401 if unknown); authorization says what you
// may do (403 if known but not allowed). Covers the policies can-edit-quotes and can-delete-quote
// for both the API's own tokens and Entra tokens.
public sealed class AuthorizationPolicyTests : IClassFixture<EntraIdApiFactory>
{
    private const string OtherEntraUser = "12121212-3434-5656-7878-909090909090";
    private readonly EntraIdApiFactory _factory;
    private readonly ITestOutputHelper _output;

    public AuthorizationPolicyTests(EntraIdApiFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output; // shown under "Standard Output Messages" with: dotnet test --logger "console;verbosity=detailed"
    }

    // ----- Claims the policies read -----

    [Fact]
    public async Task LocalToken_CarriesQuotesWriteScope_AndLocalOwnerId()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();
        var user = await _factory.SeedUserAsync();

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal([Scopes.QuotesWrite], me!.Scopes);
        Assert.Empty(me.Roles);
        Assert.Equal($"local:{user.Id}", me.OwnerId);
    }

    [Fact]
    public async Task ModeratorLocalToken_CarriesQuotesAdminRole()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync(QuotesApiFactory.ModeratorEmail);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal([Roles.QuotesAdmin], me!.Roles);
    }

    [Fact]
    public async Task EntraToken_ScpIsSplitIntoScopes_AndOwnerIdUsesOid()
    {
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken());

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(["access_as_user", Scopes.QuotesWrite], me!.Scopes);
        Assert.Equal($"entra:{EntraIdApiFactory.UserObjectId}", me.OwnerId);
    }

    // ----- can-edit-quotes: POST requires quotes.write -----

    [Fact]
    public async Task Post_LocalUser_Returns201_AndRecordsOwner()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();
        var user = await _factory.SeedUserAsync();

        var id = await CreateQuoteAsync(client);

        Assert.Equal($"local:{user.Id}", await OwnerOfAsync(id));
    }

    [Fact]
    public async Task Post_EntraUserWithQuotesWrite_Returns201_AndRecordsOwner()
    {
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken());

        var id = await CreateQuoteAsync(client);

        Assert.Equal($"entra:{EntraIdApiFactory.UserObjectId}", await OwnerOfAsync(id));
    }

    [Fact]
    public async Task Post_EntraTokenWithoutQuotesWrite_Returns403()
    {
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken(scopes: "access_as_user"));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Post_EntraTokenWithNoScopesAtAll_Returns403()
    {
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken(scopes: null));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Post_ScopeMatchIsExact_NotSubstring()
    {
        // "quotes.write.extra" contains "quotes.write" but is a different scope.
        using var client = _factory.CreateClientWithToken(
            _factory.CreateEntraToken(scopes: "quotes.write.extra quotes.writer"));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Post_EntraTokenWithoutUser_Returns403()
    {
        // Has quotes.write but no oid (app-only style): nobody to own the quote.
        using var client = _factory.CreateClientWithToken(_factory.CreateEntraToken(objectId: ""));

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Post_WithoutToken_Is401_Not403()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ----- can-delete-quote: quotes.write AND (owner OR moderator) -----

    [Fact]
    public async Task Delete_OwnQuote_LocalUser_Returns204()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();
        var id = await CreateQuoteAsync(client);

        var response = await client.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Delete_SomeoneElsesQuote_LocalUser_Returns403_AndQuoteIsKept()
    {
        using var owner = await _factory.CreateAuthenticatedClientAsync();
        using var other = await _factory.CreateAuthenticatedClientAsync(QuotesApiFactory.OtherEmail);
        var id = await CreateQuoteAsync(owner);

        var response = await other.DeleteAsync($"/api/quotes/{id}");

        _output.WriteLine($"Policy:   {Policies.CanDeleteQuote} (custom QuoteOwnerRequirement)");
        _output.WriteLine($"Quote:    #{id}, owned by {QuotesApiFactory.TestEmail}");
        _output.WriteLine($"Request:  DELETE /api/quotes/{id} as {QuotesApiFactory.OtherEmail}");
        _output.WriteLine($"Response: {(int)response.StatusCode} {response.StatusCode}");
        _output.WriteLine($"Quote still exists: {!await IsDeletedAsync(id)}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await IsDeletedAsync(id));
    }

    [Fact]
    public async Task Delete_OwnQuote_EntraUser_Returns204_EvenWithV1Token()
    {
        // Created with a v2.0 token, deleted with a v1.0 token: different "iss", same user (oid).
        using var v2 = _factory.CreateClientWithToken(_factory.CreateEntraToken());
        using var v1 = _factory.CreateClientWithToken(_factory.CreateEntraToken(
            issuer: EntraIdApiFactory.V1Issuer, audience: EntraIdApiFactory.AppIdUri));
        var id = await CreateQuoteAsync(v2);

        var response = await v1.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Delete_AnotherEntraUsersQuote_Returns403()
    {
        using var owner = _factory.CreateClientWithToken(_factory.CreateEntraToken());
        using var other = _factory.CreateClientWithToken(_factory.CreateEntraToken(objectId: OtherEntraUser));
        var id = await CreateQuoteAsync(owner);

        var response = await other.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await IsDeletedAsync(id));
    }

    [Fact]
    public async Task Delete_AcrossProviders_Returns403()
    {
        // An Entra user can't delete a local user's quote, and the reverse.
        using var local = await _factory.CreateAuthenticatedClientAsync();
        using var entra = _factory.CreateClientWithToken(_factory.CreateEntraToken());
        var localQuote = await CreateQuoteAsync(local);
        var entraQuote = await CreateQuoteAsync(entra);

        Assert.Equal(HttpStatusCode.Forbidden, (await entra.DeleteAsync($"/api/quotes/{localQuote}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await local.DeleteAsync($"/api/quotes/{entraQuote}")).StatusCode);
    }

    [Fact]
    public async Task Delete_OwnQuote_WithoutQuotesWrite_Returns403()
    {
        // Owning the quote isn't enough: the token must also carry quotes.write.
        using var writer = _factory.CreateClientWithToken(_factory.CreateEntraToken());
        using var readOnly = _factory.CreateClientWithToken(_factory.CreateEntraToken(scopes: "access_as_user"));
        var id = await CreateQuoteAsync(writer);

        var response = await readOnly.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Delete_LocalModerator_CanDeleteAnyonesQuote()
    {
        using var owner = _factory.CreateClientWithToken(_factory.CreateEntraToken());
        using var moderator = await _factory.CreateAuthenticatedClientAsync(QuotesApiFactory.ModeratorEmail);
        var id = await CreateQuoteAsync(owner);

        var response = await moderator.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Delete_EntraModerator_CanDeleteAnyonesQuote()
    {
        using var owner = await _factory.CreateAuthenticatedClientAsync();
        using var moderator = _factory.CreateClientWithToken(
            _factory.CreateEntraToken(objectId: OtherEntraUser, roles: Roles.QuotesAdmin));
        var id = await CreateQuoteAsync(owner);

        var response = await moderator.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Delete_QuoteWithoutOwner_OnlyModeratorMayDelete()
    {
        var id = await SeedLegacyQuoteAsync();
        using var user = await _factory.CreateAuthenticatedClientAsync();
        using var moderator = await _factory.CreateAuthenticatedClientAsync(QuotesApiFactory.ModeratorEmail);

        var asUser = await user.DeleteAsync($"/api/quotes/{id}");
        var asModerator = await moderator.DeleteAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, asModerator.StatusCode);
    }

    [Fact]
    public async Task Delete_MissingQuote_Returns404_Not403()
    {
        using var client = await _factory.CreateAuthenticatedClientAsync();

        var response = await client.DeleteAsync("/api/quotes/987654");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ----- ScopeClaims -----

    [Fact]
    public void ScopeClaims_SplitsScpAndScope_IntoOneClaimEach_WithoutDuplicates()
    {
        var identity = new ClaimsIdentity(
        [
            new Claim("scp", "access_as_user  quotes.write"),
            new Claim("scope", "quotes.write other")
        ], "test");

        ScopeClaims.Expand(identity);

        Assert.Empty(identity.FindAll("scp"));
        Assert.Equal(
            ["access_as_user", "quotes.write", "other"],
            identity.FindAll(Scopes.ClaimType).Select(c => c.Value));
    }

    // ----- Helpers -----

    private static async Task<int> CreateQuoteAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/quotes", NewQuote());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    /// <summary>A row as it exists after the migration for quotes created before Piece 2: OwnerId NULL.</summary>
    private async Task<int> SeedLegacyQuoteAsync()
    {
        var id = Random.Shared.Next(100_000, 1_000_000);
        await using var db = _factory.CreateDbContext();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO Quotes (Id, Author, Text, IsDeleted, OwnerId) VALUES ({id}, 'Legacy', 'Created before ownership', 0, NULL)");
        return id;
    }

    private async Task<string?> OwnerOfAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        return (await db.Quotes.SingleAsync(q => q.Id == id)).OwnerId;
    }

    private async Task<bool> IsDeletedAsync(int id)
    {
        await using var db = _factory.CreateDbContext();
        return (await db.Quotes.IgnoreQueryFilters().SingleAsync(q => q.Id == id)).IsDeleted;
    }

    private static CreateQuoteRequest NewQuote() =>
        new("Epictetus", "It's not what happens to you, but how you react to it that matters.");
}

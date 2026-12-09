using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Day 3 Piece 3: "policies on every mutating endpoint", checked against the real route table
/// rather than a hand-kept list. A new MapPost/MapPut/MapPatch/MapDelete that forgets
/// .RequireAuthorization(policy) fails here, in CI, before it can ship.
/// </summary>
public sealed class EndpointAuthorizationCoverageTests : IClassFixture<EntraIdApiFactory>
{
    private static readonly string[] MutatingMethods = ["POST", "PUT", "PATCH", "DELETE"];

    /// <summary>
    /// The only mutating endpoints allowed to be anonymous: they are how a caller gets (or gives up)
    /// a token, so they can't require one. They authenticate the caller by credentials or refresh token.
    /// </summary>
    private static readonly string[] AnonymousMutatingEndpoints = ["Login", "RefreshToken", "Logout"];

    private readonly EntraIdApiFactory _factory;

    public EndpointAuthorizationCoverageTests(EntraIdApiFactory factory) => _factory = factory;

    [Fact]
    public void EveryMutatingEndpoint_RequiresANamedPolicy_UnlessItIsATokenEndpoint()
    {
        var unprotected = Endpoints()
            .Where(e => e.IsMutating
                        && !AnonymousMutatingEndpoints.Contains(e.Name)
                        && (e.AllowsAnonymous || e.Policies.Length == 0))
            .Select(e => e.Display)
            .ToList();

        Assert.True(unprotected.Count == 0,
            "Mutating endpoints without an authorization policy: " + string.Join(", ", unprotected));
    }

    [Fact]
    public void OnlyTheTokenEndpoints_AreAnonymousAmongMutatingEndpoints()
    {
        var anonymous = Endpoints()
            .Where(e => e.IsMutating && e.AllowsAnonymous)
            .Select(e => e.Name)
            .Order()
            .ToArray();

        Assert.Equal(AnonymousMutatingEndpoints.Order(), anonymous);
    }

    [Fact]
    public void EveryEndpoint_MakesAnExplicitAuthorizationDecision()
    {
        // Not strictly needed (the fallback policy covers the rest), but an endpoint should say what
        // it wants instead of relying on the default.
        var implicitEndpoints = Endpoints()
            .Where(e => !e.AllowsAnonymous && !e.RequiresAuthorization)
            .Select(e => e.Display)
            .ToList();

        Assert.True(implicitEndpoints.Count == 0,
            "Endpoints with no AllowAnonymous or RequireAuthorization: " + string.Join(", ", implicitEndpoints));
    }

    [Fact]
    public async Task EveryPolicyNamedByAnEndpoint_IsRegistered()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var policy in Endpoints().SelectMany(e => e.Policies).Distinct())
            Assert.True(await provider.GetPolicyAsync(policy) is not null, $"Policy '{policy}' is not registered.");
    }

    [Fact]
    public async Task FallbackPolicy_RequiresAnAuthenticatedUser()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        var fallback = await provider.GetFallbackPolicyAsync();

        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements,
            r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public async Task UnknownRoute_Anonymous_Returns401_DoesNotRevealWhichRoutesExist()
    {
        using var client = _factory.CreateClient();

        var response = await client.PutAsync("/api/does-not-exist", content: null);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void QuoteMutations_UseTheExpectedPolicies()
    {
        var byName = Endpoints().ToDictionary(e => e.Name);

        Assert.Equal([Policies.CanEditQuotes], byName["CreateQuote"].Policies);
        Assert.Equal([Policies.CanDeleteQuote], byName["DeleteQuote"].Policies);
    }

    private sealed record EndpointInfo(
        string Name, string Display, string[] Methods, bool AllowsAnonymous, bool RequiresAuthorization, string[] Policies)
    {
        public bool IsMutating => Methods.Any(m => MutatingMethods.Contains(m, StringComparer.OrdinalIgnoreCase));
    }

    private List<EndpointInfo> Endpoints()
    {
        var endpoints = _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e =>
            {
                var methods = e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()
                    ?.HttpMethods.ToArray() ?? [];
                var authorize = e.Metadata.GetOrderedMetadata<IAuthorizeData>();
                return new EndpointInfo(
                    Name: e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? e.RoutePattern.RawText!,
                    Display: $"{string.Join("/", methods)} {e.RoutePattern.RawText}",
                    Methods: methods,
                    AllowsAnonymous: e.Metadata.GetMetadata<IAllowAnonymous>() is not null,
                    RequiresAuthorization: authorize.Count > 0,
                    Policies: authorize.Select(a => a.Policy).OfType<string>().ToArray());
            })
            .ToList();

        Assert.NotEmpty(endpoints); // guard against the test silently checking nothing
        return endpoints;
    }
}

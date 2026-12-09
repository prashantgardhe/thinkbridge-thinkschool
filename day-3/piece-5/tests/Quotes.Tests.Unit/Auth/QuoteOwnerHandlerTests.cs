using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace Quotes.Tests.Unit.Auth;

/// <summary>The ownership rule with the repository mocked (NSubstitute): no database, no HTTP server.</summary>
public sealed class QuoteOwnerHandlerTests
{
    private const string Issuer = "QuotesApi";

    [Fact]
    public async Task HandleAsync_CallerOwnsTheQuote_Succeeds()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("A", "T", "local:7").Value);
        var handler = new QuoteOwnerHandler(quotes, new CallerIdentity(new JwtOptions { Issuer = Issuer }));
        var context = AuthorizationContext(quoteIdInRoute: "5", callerSub: "7");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_QuoteOwnedBySomeoneElse_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("A", "T", "local:99").Value);
        var handler = new QuoteOwnerHandler(quotes, new CallerIdentity(new JwtOptions { Issuer = Issuer }));
        var context = AuthorizationContext(quoteIdInRoute: "5", callerSub: "7");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse("the moderator handler may still allow it; otherwise 403");
    }

    [Fact]
    public async Task HandleAsync_QuoteDoesNotExist_SucceedsSoTheEndpointAnswers404()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns((Quote?)null);
        var handler = new QuoteOwnerHandler(quotes, new CallerIdentity(new JwtOptions { Issuer = Issuer }));
        var context = AuthorizationContext(quoteIdInRoute: "5", callerSub: "7");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_NoQuoteIdInRoute_DoesNotSucceedAndNeverQueries()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, new CallerIdentity(new JwtOptions { Issuer = Issuer }));
        var context = AuthorizationContext(quoteIdInRoute: null, callerSub: "7");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    private static AuthorizationHandlerContext AuthorizationContext(string? quoteIdInRoute, string callerSub)
    {
        var http = new DefaultHttpContext();
        if (quoteIdInRoute is not null)
            http.Request.RouteValues["id"] = quoteIdInRoute;

        var caller = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("iss", Issuer), new Claim("sub", callerSub)], authenticationType: "test"));

        return new AuthorizationHandlerContext([new QuoteOwnerRequirement()], caller, http);
    }
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Middleware;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// End-to-end cancellation: the HTTP client cancels while a Collection request is
/// parked inside an EF Core SQL command. Passing proves the client's token
/// reached HttpContext.RequestAborted → endpoint → repository → EF Core command,
/// that the command was cancelled rather than completed, and that nothing was
/// persisted.
/// </summary>
public sealed class CollectionCancellationTests
{
    private static readonly TimeSpan SignalTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task CreateCollection_ClientCancelsDuringInsert_InsertIsCancelledAndNothingIsSaved()
    {
        using var factory = new QuotesApiFactory();
        using var client = factory.CreateClient(); // host + migrations run here, before arming

        factory.Interceptor.Arm("INSERT INTO \"Collections\"");

        await AssertRequestCancelledInFlightAsync(factory, token =>
            client.PostAsJsonAsync(
                "/api/collections",
                new CreateCollectionRequest("Stoic quotes", 7),
                token));

        await using var db = factory.CreateDbContext();
        Assert.False(await db.Collections.AnyAsync());
    }

    [Fact]
    public async Task AddQuoteToCollection_ClientCancelsDuringLoad_LoadIsCancelledAndNoItemIsAdded()
    {
        using var factory = new QuotesApiFactory();
        using var client = factory.CreateClient();
        var collectionId = await CreateCollectionAsync(client);

        factory.Interceptor.Arm("FROM \"Collections\"");

        await AssertRequestCancelledInFlightAsync(factory, token =>
            client.PostAsJsonAsync(
                $"/api/collections/{collectionId}/items",
                new AddQuoteToCollectionRequest(42),
                token));

        await using var db = factory.CreateDbContext();
        var collection = await db.Collections.Include(c => c.Items).SingleAsync();
        Assert.Empty(collection.Items);
    }

    [Fact]
    public async Task RemoveQuoteFromCollection_ClientCancelsDuringSave_DeleteIsRolledBack()
    {
        using var factory = new QuotesApiFactory();
        using var client = factory.CreateClient();
        var collectionId = await CreateCollectionAsync(client);
        var added = await client.PostAsJsonAsync(
            $"/api/collections/{collectionId}/items", new AddQuoteToCollectionRequest(42));
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        // The load succeeds; the SaveChangesAsync DELETE is the command held in flight.
        factory.Interceptor.Arm("DELETE FROM \"CollectionItems\"");

        await AssertRequestCancelledInFlightAsync(factory, token =>
            client.DeleteAsync($"/api/collections/{collectionId}/items/42", token));

        await using var db = factory.CreateDbContext();
        var collection = await db.Collections.Include(c => c.Items).SingleAsync();
        Assert.Contains(collection.Items, item => item.QuoteId == 42);
    }

    private static async Task AssertRequestCancelledInFlightAsync(
        QuotesApiFactory factory,
        Func<CancellationToken, Task<HttpResponseMessage>> sendRequest)
    {
        using var cts = new CancellationTokenSource();

        var requestTask = sendRequest(cts.Token);

        // Deterministic sync point: the SQL command is now executing inside EF Core.
        await factory.Interceptor.Started.Task.WaitAsync(SignalTimeout);
        Assert.True(factory.Interceptor.ReceivedCancellableToken,
            "EF Core received CancellationToken.None, so a layer dropped the request token.");

        cts.Cancel();

        // 1. Client side: the call is cancelled. There is no response to read; the
        //    connection is gone, so a 499 can never be observed from here.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => requestTask);

        // 2. Database side: the in-flight EF Core command saw the cancellation
        //    and did not run to completion.
        await factory.Interceptor.CancellationObserved.Task.WaitAsync(SignalTimeout);
        Assert.False(factory.Interceptor.CompletedWithoutCancellation);

        // 3. Server side: the OperationCanceledException travelled back up the
        //    stack, was handled by ExceptionMiddleware (not turned into a 500 and
        //    not left as a 200), and the request was logged as 499.
        var outcome = await factory.AbortedRequests.Outcome.Task.WaitAsync(SignalTimeout);
        Assert.Null(outcome.EscapedException);
        Assert.Equal(ExceptionMiddleware.StatusCodeClientClosedRequest, outcome.StatusCode);
    }

    private static async Task<int> CreateCollectionAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Stoic quotes", 7));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CollectionResponse>();
        return body!.Id;
    }
}

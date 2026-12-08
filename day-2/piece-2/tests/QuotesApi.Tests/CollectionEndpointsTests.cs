using System.Net;
using System.Net.Http.Json;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Regression checks: with cancellation wired through, normal (non-cancelled)
/// Collection requests still behave exactly as before.
/// </summary>
public sealed class CollectionEndpointsTests : IClassFixture<QuotesApiFactory>
{
    private readonly HttpClient _client;

    public CollectionEndpointsTests(QuotesApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreateAddRemove_HappyPath_ReturnsExpectedStatusCodes()
    {
        var created = await _client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Favourites", 1));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var collection = await created.Content.ReadFromJsonAsync<CollectionResponse>();
        Assert.NotNull(collection);
        Assert.Equal("Favourites", collection.Name);

        var added = await _client.PostAsJsonAsync(
            $"/api/collections/{collection.Id}/items", new AddQuoteToCollectionRequest(5));
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var afterAdd = await added.Content.ReadFromJsonAsync<CollectionResponse>();
        Assert.Contains(afterAdd!.Items, item => item.QuoteId == 5);

        var duplicate = await _client.PostAsJsonAsync(
            $"/api/collections/{collection.Id}/items", new AddQuoteToCollectionRequest(5));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var removed = await _client.DeleteAsync($"/api/collections/{collection.Id}/items/5");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task CreateCollection_InvalidName_ReturnsBadRequest()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("ab", 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AddQuote_UnknownCollection_ReturnsNotFound()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/collections/999999/items", new AddQuoteToCollectionRequest(1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

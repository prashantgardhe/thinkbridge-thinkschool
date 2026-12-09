using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Integration tests: real endpoints, repository, EF Core and SQLite.
/// POST and DELETE now require a token, so these use a logged-in client;
/// the unauthenticated cases live in QuoteAuthorizationTests.
/// </summary>
public sealed class QuoteEndpointsTests : IClassFixture<QuotesApiFactory>, IAsyncLifetime
{
    private readonly QuotesApiFactory _factory;
    private HttpClient _client = null!;

    public QuoteEndpointsTests(QuotesApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync() => _client = await _factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CreateQuote_ValidRequest_PersistsAndCanBeRetrieved()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/quotes", new CreateQuoteRequest("  Marcus Aurelius ", "The obstacle is the way."));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
        Assert.Equal("Marcus Aurelius", created!.Author);

        var fetched = await _client.GetFromJsonAsync<QuoteResponse>($"/api/quotes/{created.Id}");
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task CreateQuote_InvalidRequest_Returns400WithDomainErrors()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/quotes", new CreateQuoteRequest(new string('a', 201), ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal(["Author cannot exceed 200 characters."], problem!.Errors["author"]);
        Assert.Equal(["Text is required."], problem.Errors["text"]);
    }

    [Fact]
    public async Task DeleteQuote_SoftDeletes_HiddenFromReadsButRowKept()
    {
        var created = await CreateQuoteAsync("Epictetus", "No man is free who is not master of himself.");

        var delete = await _client.DeleteAsync($"/api/quotes/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        // Excluded from GET by id and from the list.
        var get = await _client.GetAsync($"/api/quotes/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        var page = await _client.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes?size=100");
        Assert.DoesNotContain(page!.Items, q => q.Id == created.Id);

        // But the row is still in the database, flagged as deleted.
        await using var db = _factory.CreateDbContext();
        var row = await db.Quotes.IgnoreQueryFilters().SingleAsync(q => q.Id == created.Id);
        Assert.True(row.IsDeleted);
        Assert.Equal(created.Text, row.Text);
    }

    [Fact]
    public async Task DeleteQuote_AlreadyDeleted_Returns404()
    {
        var created = await CreateQuoteAsync("Zeno", "Well-being is realized by small steps.");
        await _client.DeleteAsync($"/api/quotes/{created.Id}");

        var second = await _client.DeleteAsync($"/api/quotes/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
    }

    [Fact]
    public async Task ListQuotes_TotalCountExcludesDeletedQuotes()
    {
        var before = await _client.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes");
        var created = await CreateQuoteAsync("Cato", "I begin to speak only when I am certain.");
        await _client.DeleteAsync($"/api/quotes/{created.Id}");

        var after = await _client.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes");

        Assert.Equal(before!.TotalCount, after!.TotalCount);
    }

    private async Task<QuoteResponse> CreateQuoteAsync(string author, string text)
    {
        var response = await _client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest(author, text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!;
    }
}

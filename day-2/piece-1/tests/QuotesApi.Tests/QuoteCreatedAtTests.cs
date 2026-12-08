using System.Net;
using System.Net.Http.Json;
using QuotesApi.Contracts;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// The payoff of IClock: CreatedAt is an exact, predictable value in tests
/// instead of "somewhere around now".
/// </summary>
public sealed class QuoteCreatedAtTests : IDisposable
{
    private readonly QuotesApiFactory _factory = new();
    private readonly HttpClient _client;

    public QuoteCreatedAtTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Post_stamps_CreatedAt_with_the_clock_time()
    {
        var response = await _client.PostAsJsonAsync("/api/quotes",
            new CreateQuoteRequest("Knuth", "Premature optimization is the root of all evil."));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
        Assert.NotNull(created);
        Assert.Equal(QuotesApiFactory.FixedNow, created.CreatedAt);
    }

    [Fact]
    public async Task CreatedAt_survives_the_database_round_trip()
    {
        var post = await _client.PostAsJsonAsync("/api/quotes",
            new CreateQuoteRequest("Hopper", "It's easier to ask forgiveness than it is to get permission."));
        var created = await post.Content.ReadFromJsonAsync<QuoteResponse>();

        var fetched = await _client.GetFromJsonAsync<QuoteResponse>($"/api/quotes/{created!.Id}");

        Assert.NotNull(fetched);
        Assert.Equal(QuotesApiFactory.FixedNow, fetched.CreatedAt);
    }

    [Fact]
    public async Task Each_quote_gets_the_time_the_clock_shows_when_it_is_created()
    {
        var first = await CreateAsync("Dijkstra", "Simplicity is prerequisite for reliability.");

        _factory.Clock.Advance(TimeSpan.FromHours(2));
        var second = await CreateAsync("Liskov", "Abstraction is the key.");

        Assert.Equal(QuotesApiFactory.FixedNow, first.CreatedAt);
        Assert.Equal(QuotesApiFactory.FixedNow.AddHours(2), second.CreatedAt);
    }

    [Fact]
    public async Task Invalid_request_is_rejected_and_nothing_is_stored()
    {
        var response = await _client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("", ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var page = await _client.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes");
        Assert.Equal(0, page!.TotalCount);
    }

    private async Task<QuoteResponse> CreateAsync(string author, string text)
    {
        var response = await _client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest(author, text));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!;
    }
}

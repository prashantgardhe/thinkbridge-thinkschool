using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<(IReadOnlyList<Quote> Items, int TotalCount)> GetPageAsync(
        int page, int size, CancellationToken cancellationToken);

    Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);

    // Per-author lookups. Fine for one author; called in a loop over all authors they become N+1.
    Task<IReadOnlyList<string>> GetAuthorNamesAsync(CancellationToken cancellationToken);
    Task<int> CountByAuthorAsync(string author, CancellationToken cancellationToken);
    Task<string> GetLatestTextByAuthorAsync(string author, CancellationToken cancellationToken);
}

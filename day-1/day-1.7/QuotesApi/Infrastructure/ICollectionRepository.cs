
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public interface ICollectionRepository
{
    Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);
}

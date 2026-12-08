
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public interface ICollectionRepository
{
    Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        int id,
        CancellationToken cancellationToken);
}

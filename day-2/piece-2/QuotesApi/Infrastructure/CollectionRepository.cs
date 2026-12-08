
using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class CollectionRepository : ICollectionRepository
{
    private readonly QuotesDbContext _context;

    public CollectionRepository(QuotesDbContext context)
    {
        _context = context;
    }

    public async Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return await _context.Collections
            .Include(collection => collection.Items)
            .FirstOrDefaultAsync(
                collection => collection.Id == id,
                cancellationToken);
    }

    public async Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        // Add only starts tracking the entity; it does no I/O, so the sync
        // overload is correct. The database round-trip (and the place the
        // token matters) is SaveChangesAsync.
        _context.Collections.Add(collection);

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        // The collection is loaded as a tracked entity.
        // SaveChanges persists changes made through the aggregate root.
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var collection = await _context.Collections
            .FirstOrDefaultAsync(
                collection => collection.Id == id,
                cancellationToken);

        if (collection is null)
            return;

        _context.Collections.Remove(collection);

        await _context.SaveChangesAsync(cancellationToken);
    }
}

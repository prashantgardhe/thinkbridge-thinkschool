using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;
using QuotesApi.Tests.Infrastructure;

namespace QuotesApi.Tests;

/// <summary>
/// Repository-level checks that each method hands its token to EF Core: an
/// already-cancelled token must stop the database work rather than be ignored.
/// </summary>
public sealed class CollectionRepositoryCancellationTests : IClassFixture<QuotesApiFactory>
{
    private readonly QuotesApiFactory _factory;

    public CollectionRepositoryCancellationTests(QuotesApiFactory factory)
    {
        _factory = factory;
        _ = factory.Server; // start the host so migrations have created the schema
    }

    [Fact]
    public async Task AddAsync_CancelledToken_ThrowsAndPersistsNothing()
    {
        var name = $"Cancelled-{Guid.NewGuid():N}";
        await using (var db = _factory.CreateDbContext())
        {
            var repository = new CollectionRepository(db);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.AddAsync(new Collection(name, 1), Cancelled()));
        }

        await using var verify = _factory.CreateDbContext();
        Assert.False(await verify.Collections.AnyAsync(c => c.Name == name));
    }

    [Fact]
    public async Task GetByIdAsync_CancelledToken_Throws()
    {
        await using var db = _factory.CreateDbContext();
        var repository = new CollectionRepository(db);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetByIdAsync(1, Cancelled()));
    }

    [Fact]
    public async Task UpdateAsync_CancelledToken_ThrowsAndPersistsNothing()
    {
        int id;
        await using (var setup = _factory.CreateDbContext())
        {
            var collection = new Collection("Update target", 1);
            setup.Collections.Add(collection);
            await setup.SaveChangesAsync();
            id = collection.Id;
        }

        await using (var db = _factory.CreateDbContext())
        {
            var repository = new CollectionRepository(db);
            var collection = await repository.GetByIdAsync(id, CancellationToken.None);
            collection!.AddItem(9);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.UpdateAsync(collection, Cancelled()));
        }

        await using var verify = _factory.CreateDbContext();
        var stored = await verify.Collections.Include(c => c.Items).SingleAsync(c => c.Id == id);
        Assert.Empty(stored.Items);
    }

    [Fact]
    public async Task DeleteAsync_CancelledToken_Throws()
    {
        await using var db = _factory.CreateDbContext();
        var repository = new CollectionRepository(db);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.DeleteAsync(1, Cancelled()));
    }

    private static CancellationToken Cancelled() => new(canceled: true);
}

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Infrastructure;

namespace Quotes.Tests.Unit.Fakes;

/// <summary>
/// A private SQLite database living in memory for one test. RefreshTokenService relies on
/// transactions and ExecuteUpdateAsync, which a mock can't reproduce, so its tests run against
/// this instead: real SQL, no files, gone when disposed.
/// </summary>
public sealed class InMemoryDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public InMemoryDatabase()
    {
        _connection.Open(); // the database lives as long as this connection stays open
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    /// <summary>A fresh context on the same database (no cached entities), e.g. for assertions.</summary>
    public QuotesDbContext NewContext() =>
        new(new DbContextOptionsBuilder<QuotesDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}

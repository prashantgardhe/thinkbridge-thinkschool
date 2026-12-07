
using QuotesApi.Domain.ValueObjects;

namespace QuotesApi.Domain;

public sealed class Collection
{
    private readonly List<CollectionItem> _items = [];

    // Required by Entity Framework Core
    private Collection()
    {
    }

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int OwnerId { get; private set; }

    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    public Collection(string name, int ownerId)
    {
        ValidateName(name);

        if (ownerId <= 0)
            throw new ArgumentException("OwnerId must be greater than zero.");

        Name = name.Trim();
        OwnerId = ownerId;
    }

    public void AddItem(int quoteId)
    {
        if (quoteId <= 0)
            throw new ArgumentException("QuoteId must be greater than zero.");

        if (_items.Count >= 50)
            throw new InvalidOperationException(
                "A collection cannot contain more than 50 quotes.");

        if (_items.Any(item => item.QuoteId == quoteId))
            throw new InvalidOperationException(
                "This quote already exists in the collection.");

        _items.Add(new CollectionItem(
            quoteId,
            DateTimeOffset.UtcNow
        ));
    }

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(
            item => item.QuoteId == quoteId);

        if (item is null)
            throw new InvalidOperationException(
                "Quote does not exist in this collection.");

        _items.Remove(item);
    }

    public void Rename(string name)
    {
        ValidateName(name);
        Name = name.Trim();
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Collection name is required.");

        var trimmedName = name.Trim();

        if (trimmedName.Length < 3 || trimmedName.Length > 80)
            throw new ArgumentException(
                "Collection name must be between 3 and 80 characters.");
    }
}


namespace QuotesApi.Contracts;

public sealed record CollectionItemResponse(
    int QuoteId,
    DateTimeOffset AddedAt
);

public sealed record CollectionResponse(
    int Id,
    string Name,
    int OwnerId,
    IReadOnlyCollection<CollectionItemResponse> Items
);

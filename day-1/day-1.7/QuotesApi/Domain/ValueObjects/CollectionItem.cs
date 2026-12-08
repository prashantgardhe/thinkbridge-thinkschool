
namespace QuotesApi.Domain.ValueObjects;

public sealed record CollectionItem(
    int QuoteId,
    DateTimeOffset AddedAt
);

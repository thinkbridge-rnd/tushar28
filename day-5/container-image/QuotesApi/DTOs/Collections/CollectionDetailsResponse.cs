namespace QuotesApi.DTOs.Collections;

public record CollectionDetailsResponse(
    int Id,
    string Name,
    int OwnerId,
    IReadOnlyList<CollectionQuoteResponse> Quotes
);

public record CollectionQuoteResponse(
    int QuoteId,
    string Author,
    string Text,
    DateTime AddedAt
);

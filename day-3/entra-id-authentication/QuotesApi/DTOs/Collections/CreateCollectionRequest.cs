namespace QuotesApi.DTOs.Collections;

public record CreateCollectionRequest(
    string Name,
    int OwnerId
);
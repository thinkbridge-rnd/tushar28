
namespace QuotesApi.DTOs;

public record QuoteResponse(
    int Id,
    string Author,
    string Text,
    DateTime CreatedAt
);

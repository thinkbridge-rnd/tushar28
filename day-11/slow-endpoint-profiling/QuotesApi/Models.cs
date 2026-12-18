namespace QuotesApi;

public class Author
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string KnownFor { get; set; } = string.Empty;
}

public class Quote
{
    public int Id { get; set; }

    public int AuthorId { get; set; }

    // No max length, so EF Core maps it to nvarchar(max).
    public string Text { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

public record AuthorWithQuotes(
    int Id,
    string Name,
    string KnownFor,
    int QuoteCount,
    IReadOnlyList<AuthorQuote> LatestQuotes);

public record AuthorQuote(int Id, string Text, DateTime CreatedAt);

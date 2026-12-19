namespace QuotesApi;

// The write model: normalized tables, one entity per table, no screen fields.
// Commands load and save these through change tracking. Queries never return
// them.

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

    public string Text { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

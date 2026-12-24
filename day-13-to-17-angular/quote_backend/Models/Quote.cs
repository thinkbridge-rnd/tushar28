using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Models;

public class Quote
{
    public const int AuthorMinLength = 2;
    public const int AuthorMaxLength = 100;
    public const int TextMinLength = 5;
    public const int TextMaxLength = 1000;

    public int Id { get; set; }

    [MaxLength(AuthorMaxLength)]
    public required string Author { get; set; }

    [MaxLength(TextMaxLength)]
    public required string Text { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>The signed-in user who added the quote. Only they can delete it.</summary>
    [MaxLength(128)]
    public required string OwnerId { get; set; }
}

public class CreateQuoteRequest
{
    [Required(ErrorMessage = "Author is required.")]
    [StringLength(Quote.AuthorMaxLength, MinimumLength = Quote.AuthorMinLength)]
    public string? Author { get; set; }

    [Required(ErrorMessage = "Quote text is required.")]
    [StringLength(Quote.TextMaxLength, MinimumLength = Quote.TextMinLength)]
    public string? Text { get; set; }
}

public record QuoteResponse(int Id, string Author, string Text, DateTime CreatedAt)
{
    public static QuoteResponse From(Quote quote) =>
        new(quote.Id, quote.Author, quote.Text, quote.CreatedAt);
}

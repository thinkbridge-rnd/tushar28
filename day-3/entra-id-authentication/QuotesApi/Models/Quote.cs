using QuotesApi.Domain;
using QuotesApi.Services;

namespace QuotesApi.Models;

public class Quote
{
    public const int AuthorMinLength = 2;

    public const int AuthorMaxLength = 100;

    public const int TextMinLength = 5;

    public const int TextMaxLength = 1000;

    public int Id { get; set; }

    public string Author { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string OwnerId { get; set; } = string.Empty;

    /// <summary>
    /// Creates a valid quote, or returns the first rule it breaks.
    /// Exactly one of the two results is non-null.
    /// </summary>
    public static (Quote? Quote, DomainError? Error) Create(
        string? author,
        string? text,
        string? ownerId,
        IClock clock)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        if (trimmedAuthor.Length is < AuthorMinLength or > AuthorMaxLength)
        {
            return (null, new DomainError(
                nameof(Author),
                $"Author must be between {AuthorMinLength} and {AuthorMaxLength} characters."));
        }

        if (trimmedText.Length is < TextMinLength or > TextMaxLength)
        {
            return (null, new DomainError(
                nameof(Text),
                $"Text must be between {TextMinLength} and {TextMaxLength} characters."));
        }

        if (string.IsNullOrWhiteSpace(ownerId))
        {
            return (null, new DomainError(
                nameof(OwnerId),
                "Owner is required."));
        }

        var quote = new Quote
        {
            Author = trimmedAuthor,
            Text = trimmedText,
            OwnerId = ownerId,
            CreatedAt = clock.UtcNow
        };

        return (quote, null);
    }
}

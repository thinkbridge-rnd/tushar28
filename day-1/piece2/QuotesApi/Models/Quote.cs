
using QuotesApi.Domain;

namespace QuotesApi.Models;

public class Quote
{
    public const int AuthorMaxLength = 200;

    public const int TextMaxLength = 1000;

    public int Id { get; private set; }

    public string Author { get; private set; } = string.Empty;

    // Assigned only in the constructor (or by EF Core when loading),
    // never afterwards, so the text is immutable after creation.
    private string _text = string.Empty;

    public string Text => _text;

    public DateTime CreatedAt { get; private set; }

    public bool IsDeleted { get; private set; }

    // EF Core constructor
    private Quote()
    {
    }

    private Quote(string author, string text)
    {
        Author = author;
        _text = text;
        CreatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Creates a valid quote, or returns the first rule it breaks.
    /// Exactly one of the two results is non-null.
    /// </summary>
    public static (Quote? Quote, DomainError? Error) Create(
        string author,
        string text)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        if (trimmedAuthor.Length is 0 or > AuthorMaxLength)
        {
            return (null, new DomainError(
                nameof(Author),
                $"Author must be between 1 and {AuthorMaxLength} characters."));
        }

        if (trimmedText.Length is 0 or > TextMaxLength)
        {
            return (null, new DomainError(
                nameof(Text),
                $"Text must be between 1 and {TextMaxLength} characters."));
        }

        return (new Quote(trimmedAuthor, trimmedText), null);
    }

    /// <summary>
    /// Soft-deletes the quote. Calling it again has no further effect.
    /// </summary>
    public void Delete()
    {
        IsDeleted = true;
    }
}

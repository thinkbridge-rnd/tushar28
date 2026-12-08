using QuotesApi.Models;

namespace QuotesApi.Services;

public class QuoteFactory
{
    private readonly IClock _clock;

    public QuoteFactory(IClock clock)
    {
        _clock = clock;
    }

    public Quote Create(string text, string author)
    {
        return new Quote
        {
            Text = text.Trim(),
            Author = author.Trim(),
            CreatedAt = _clock.UtcNow
        };
    }
}
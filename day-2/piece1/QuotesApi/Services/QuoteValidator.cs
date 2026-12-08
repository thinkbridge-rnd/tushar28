namespace QuotesApi.Services;

public class QuoteValidator : IQuoteValidator
{
    public bool IsValid(string text, string author)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        if (string.IsNullOrWhiteSpace(author))
            return false;

        if (text.Length > 500)
            return false;

        return true;
    }
}
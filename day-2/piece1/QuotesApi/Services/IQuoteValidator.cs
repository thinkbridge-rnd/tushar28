namespace QuotesApi.Services;

public interface IQuoteValidator
{
    bool IsValid(string text, string author);
}
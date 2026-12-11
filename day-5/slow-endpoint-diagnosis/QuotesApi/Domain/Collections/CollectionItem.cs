namespace QuotesApi.Domain.Collections;

public sealed class CollectionItem
{
    public int QuoteId { get; private set; }

    public DateTime AddedAt { get; private set; }

    private CollectionItem()
    {
    }

    internal CollectionItem(int quoteId)
    {
        QuoteId = quoteId;
        AddedAt = DateTime.UtcNow;
    }
}
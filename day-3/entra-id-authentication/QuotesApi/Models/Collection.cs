using QuotesApi.Domain.Collections;

namespace QuotesApi.Models;

public class Collection
{
    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int OwnerId { get; private set; }

    private readonly List<CollectionItem> _items = [];

    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    // EF Core constructor
    private Collection()
    {
    }

    public Collection(string name, int ownerId)
    {
        ValidateName(name);

        if (ownerId <= 0)
            throw new ArgumentException("Invalid owner ID.");

        Name = name.Trim();
        OwnerId = ownerId;
    }

    public void AddItem(int quoteId)
    {
        if (quoteId <= 0)
            throw new ArgumentException("Invalid quote ID.");

        if (_items.Count >= 50)
            throw new InvalidOperationException(
                "A collection cannot contain more than 50 quotes.");

        if (_items.Any(x => x.QuoteId == quoteId))
            throw new InvalidOperationException(
                "This quote already exists in the collection.");

        _items.Add(new CollectionItem(quoteId));
    }

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(
            x => x.QuoteId == quoteId);

        if (item == null)
            throw new InvalidOperationException(
                "Quote does not exist in this collection.");

        _items.Remove(item);
    }

    public void Rename(string name)
    {
        ValidateName(name);
        Name = name.Trim();
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException(
                "Collection name is required.");

        name = name.Trim();

        if (name.Length < 3 || name.Length > 80)
            throw new ArgumentException(
                "Collection name must be between 3 and 80 characters.");
    }
}
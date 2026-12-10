using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Domain;

public class CollectionTests
{
    private const int OwnerId = 7;

    private static Collection NewCollection() => new("Stoic favourites", OwnerId);

    // ---- Construction -------------------------------------------------

    [Fact]
    public void Constructor_WhenInputIsValid_TrimsNameAndSetsOwner()
    {
        var collection = new Collection("  Stoic favourites  ", OwnerId);

        collection.Name.Should().Be("Stoic favourites");
        collection.OwnerId.Should().Be(OwnerId);
        collection.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WhenNameIsBlank_Throws(string? name)
    {
        var act = () => new Collection(name!, OwnerId);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Collection name is required.");
    }

    // Length is checked after trimming, so padding cannot sneak a short name through.
    [Theory]
    [InlineData("ab")]
    [InlineData("  ab  ")]
    public void Constructor_WhenTrimmedNameIsShorterThan3_Throws(string name)
    {
        var act = () => new Collection(name, OwnerId);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Collection name must be between 3 and 80 characters.");
    }

    [Fact]
    public void Constructor_WhenNameIsLongerThan80_Throws()
    {
        var act = () => new Collection(new string('a', 81), OwnerId);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Collection name must be between 3 and 80 characters.");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(80)]
    public void Constructor_WhenNameIsExactlyAtLengthLimit_Succeeds(int length)
    {
        var collection = new Collection(new string('a', length), OwnerId);

        collection.Name.Should().HaveLength(length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WhenOwnerIdIsNotPositive_Throws(int ownerId)
    {
        var act = () => new Collection("Stoic favourites", ownerId);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Invalid owner ID.");
    }

    // ---- AddItem ------------------------------------------------------

    [Fact]
    public void AddItem_WhenQuoteIsNew_AddsIt()
    {
        var collection = NewCollection();

        collection.AddItem(42);

        collection.Items.Should().ContainSingle().Which.QuoteId.Should().Be(42);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void AddItem_WhenQuoteIdIsNotPositive_Throws(int quoteId)
    {
        var collection = NewCollection();

        var act = () => collection.AddItem(quoteId);

        act.Should().Throw<ArgumentException>().WithMessage("Invalid quote ID.");
        collection.Items.Should().BeEmpty();
    }

    [Fact]
    public void AddItem_WhenQuoteIsAlreadyInCollection_ThrowsAndKeepsOneCopy()
    {
        var collection = NewCollection();
        collection.AddItem(42);

        var act = () => collection.AddItem(42);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("This quote already exists in the collection.");
        collection.Items.Should().ContainSingle();
    }

    [Fact]
    public void AddItem_UpToFiftyQuotes_Succeeds()
    {
        var collection = NewCollection();

        for (var quoteId = 1; quoteId <= 50; quoteId++)
        {
            collection.AddItem(quoteId);
        }

        collection.Items.Should().HaveCount(50);
    }

    [Fact]
    public void AddItem_WhenCollectionAlreadyHasFiftyQuotes_RejectsTheFiftyFirst()
    {
        var collection = NewCollection();
        for (var quoteId = 1; quoteId <= 50; quoteId++)
        {
            collection.AddItem(quoteId);
        }

        var act = () => collection.AddItem(51);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("A collection cannot contain more than 50 quotes.");
        collection.Items.Should().HaveCount(50);
    }

    // ---- RemoveItem ---------------------------------------------------

    [Fact]
    public void RemoveItem_WhenQuoteIsInCollection_RemovesOnlyThatQuote()
    {
        var collection = NewCollection();
        collection.AddItem(1);
        collection.AddItem(2);

        collection.RemoveItem(1);

        collection.Items.Should().ContainSingle().Which.QuoteId.Should().Be(2);
    }

    [Fact]
    public void RemoveItem_WhenQuoteIsNotInCollection_Throws()
    {
        var collection = NewCollection();
        collection.AddItem(1);

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Quote does not exist in this collection.");
        collection.Items.Should().ContainSingle();
    }
}

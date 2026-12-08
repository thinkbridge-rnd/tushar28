
using System.Diagnostics;
using FluentAssertions;
using QuotesApi.Models;
using Xunit;

namespace Tests.Domain;

public class CollectionTests
{
    [Fact]
    public void Constructor_EmptyName_ThrowsException()
    {
        var act = () => new Collection("", 1);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_NameExceeds80Characters_ThrowsException()
    {
        var act = () => new Collection(new string('A', 81), 1);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddItem_51stItem_ThrowsException()
    {
        var collection = new Collection("My Quotes", 1);
        for (int i = 1; i <= 50; i++) collection.AddItem(i);

        var act = () => collection.AddItem(51);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AddItem_DuplicateQuoteId_ThrowsException()
    {
        var collection = new Collection("My Quotes", 1);
        collection.AddItem(10);

        var act = () => collection.AddItem(10);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RemoveItem_NonExistentQuoteId_ThrowsException()
    {
        var collection = new Collection("My Quotes", 1);

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AddThenRemove_ItemCountShouldBeZero()
    {
        var collection = new Collection("My Quotes", 1);
        collection.AddItem(10);

        collection.RemoveItem(10);

        collection.Items.Should().BeEmpty();
    }

    [Fact]
    public void DomainOperations_ShouldExecuteUnder50ms()
    {
        // Warm-up
        var warmup = new Collection("Warmup", 1);
        warmup.AddItem(1);
        warmup.RemoveItem(1);

        // Measure domain operations
        var stopwatch = Stopwatch.StartNew();

        var collection = new Collection("My Quotes", 1);

        for (int i = 1; i <= 50; i++)
            collection.AddItem(i);

        collection.RemoveItem(50);

        stopwatch.Stop();

        collection.Items.Should().HaveCount(49);

        var executionTime = stopwatch.Elapsed.TotalMilliseconds;

        Console.WriteLine(
            $"Domain execution time: {executionTime:F3} ms");

        executionTime.Should().BeLessThan(50);
    }
}

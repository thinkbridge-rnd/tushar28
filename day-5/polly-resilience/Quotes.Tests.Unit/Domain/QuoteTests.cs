using FluentAssertions;
using NSubstitute;
using QuotesApi.Domain;
using QuotesApi.Models;
using QuotesApi.Services;

namespace Quotes.Tests.Unit.Domain;

public class QuoteTests
{
    [Fact]
    public void Create_WhenInputIsValid_ReturnsQuoteWithGivenValues()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        var (quote, error) = Quote.Create(
            "Marcus Aurelius",
            "Waste no more time arguing what a good man should be.",
            "owner-123",
            clock);

        error.Should().BeNull();
        quote.Should().NotBeNull();
        quote!.Author.Should().Be("Marcus Aurelius");
        quote.Text.Should().Be("Waste no more time arguing what a good man should be.");
        quote.OwnerId.Should().Be("owner-123");
    }

    [Fact]
    public void Create_WhenInputIsValid_SetsCreatedAtFromClock()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        var (quote, _) = Quote.Create("Seneca", "Luck is preparation.", "owner-123", clock);

        quote!.CreatedAt.Should().Be(now);
    }

    [Fact]
    public void Create_WhenInputHasSurroundingWhitespace_TrimsAuthorAndText()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        var (quote, _) = Quote.Create("  Seneca  ", "  Luck is preparation.  ", "owner-123", clock);

        quote!.Author.Should().Be("Seneca");
        quote.Text.Should().Be("Luck is preparation.");
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(100, 1000)]
    public void Create_WhenLengthsAreAtBoundaries_ReturnsQuote(int authorLength, int textLength)
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        var (quote, error) = Quote.Create(
            new string('a', authorLength),
            new string('t', textLength),
            "owner-123",
            clock);

        error.Should().BeNull();
        quote.Should().NotBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenAuthorIsMissing_ReturnsAuthorError(string? author)
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create(author, "Luck is preparation.", "owner-123", clock);

        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Author", "Author must be between 2 and 100 characters."));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(101)]
    public void Create_WhenAuthorLengthIsOutOfRange_ReturnsAuthorError(int authorLength)
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create(
            new string('a', authorLength), "Luck is preparation.", "owner-123", clock);

        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Author", "Author must be between 2 and 100 characters."));
    }

    [Fact]
    public void Create_WhenAuthorIsTooShortAfterTrimming_ReturnsAuthorError()
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create("  A  ", "Luck is preparation.", "owner-123", clock);

        quote.Should().BeNull();
        error!.Field.Should().Be("Author");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenTextIsMissing_ReturnsTextError(string? text)
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create("Seneca", text, "owner-123", clock);

        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Text", "Text must be between 5 and 1000 characters."));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1001)]
    public void Create_WhenTextLengthIsOutOfRange_ReturnsTextError(int textLength)
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create(
            "Seneca", new string('t', textLength), "owner-123", clock);

        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Text", "Text must be between 5 and 1000 characters."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenOwnerIdIsMissing_ReturnsOwnerError(string? ownerId)
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create("Seneca", "Luck is preparation.", ownerId, clock);

        quote.Should().BeNull();
        error.Should().Be(new DomainError("OwnerId", "Owner is required."));
    }

    [Fact]
    public void Create_WhenAuthorAndTextAreBothInvalid_ReturnsAuthorErrorFirst()
    {
        var clock = Substitute.For<IClock>();

        var (quote, error) = Quote.Create("", "", "owner-123", clock);

        quote.Should().BeNull();
        error!.Field.Should().Be("Author");
    }
}

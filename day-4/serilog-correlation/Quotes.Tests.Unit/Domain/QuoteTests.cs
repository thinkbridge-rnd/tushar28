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
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var (quote, error) = Quote.Create(
            "Marcus Aurelius",
            "Waste no more time arguing what a good man should be.",
            "owner-123",
            clock);

        // Assert
        error.Should().BeNull();
        quote.Should().NotBeNull();
        quote!.Author.Should().Be("Marcus Aurelius");
        quote.Text.Should().Be("Waste no more time arguing what a good man should be.");
        quote.OwnerId.Should().Be("owner-123");
    }

    [Fact]
    public void Create_WhenInputIsValid_SetsCreatedAtFromClock()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        // Act
        var (quote, _) = Quote.Create("Seneca", "Luck is preparation.", "owner-123", clock);

        // Assert
        quote!.CreatedAt.Should().Be(now);
    }

    [Fact]
    public void Create_WhenInputHasSurroundingWhitespace_TrimsAuthorAndText()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var (quote, _) = Quote.Create("  Seneca  ", "  Luck is preparation.  ", "owner-123", clock);

        // Assert
        quote!.Author.Should().Be("Seneca");
        quote.Text.Should().Be("Luck is preparation.");
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(100, 1000)]
    public void Create_WhenLengthsAreAtBoundaries_ReturnsQuote(int authorLength, int textLength)
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var (quote, error) = Quote.Create(
            new string('a', authorLength),
            new string('t', textLength),
            "owner-123",
            clock);

        // Assert
        error.Should().BeNull();
        quote.Should().NotBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenAuthorIsMissing_ReturnsAuthorError(string? author)
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create(author, "Luck is preparation.", "owner-123", clock);

        // Assert
        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Author", "Author must be between 2 and 100 characters."));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(101)]
    public void Create_WhenAuthorLengthIsOutOfRange_ReturnsAuthorError(int authorLength)
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create(
            new string('a', authorLength), "Luck is preparation.", "owner-123", clock);

        // Assert
        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Author", "Author must be between 2 and 100 characters."));
    }

    [Fact]
    public void Create_WhenAuthorIsTooShortAfterTrimming_ReturnsAuthorError()
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create("  A  ", "Luck is preparation.", "owner-123", clock);

        // Assert
        quote.Should().BeNull();
        error!.Field.Should().Be("Author");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WhenTextIsMissing_ReturnsTextError(string? text)
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create("Seneca", text, "owner-123", clock);

        // Assert
        quote.Should().BeNull();
        error.Should().Be(new DomainError(
            "Text", "Text must be between 5 and 1000 characters."));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1001)]
    public void Create_WhenTextLengthIsOutOfRange_ReturnsTextError(int textLength)
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create(
            "Seneca", new string('t', textLength), "owner-123", clock);

        // Assert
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
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create("Seneca", "Luck is preparation.", ownerId, clock);

        // Assert
        quote.Should().BeNull();
        error.Should().Be(new DomainError("OwnerId", "Owner is required."));
    }

    [Fact]
    public void Create_WhenAuthorAndTextAreBothInvalid_ReturnsAuthorErrorFirst()
    {
        // Arrange
        var clock = Substitute.For<IClock>();

        // Act
        var (quote, error) = Quote.Create("", "", "owner-123", clock);

        // Assert
        quote.Should().BeNull();
        error!.Field.Should().Be("Author");
    }
}

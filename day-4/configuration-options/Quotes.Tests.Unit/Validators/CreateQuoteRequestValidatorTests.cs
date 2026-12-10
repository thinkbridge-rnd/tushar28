using FluentAssertions;
using QuotesApi.DTOs;
using QuotesApi.Validators;

namespace Quotes.Tests.Unit.Validators;

public class CreateQuoteRequestValidatorTests
{
    [Fact]
    public void Validate_WhenRequestIsValid_ReturnsNoErrors()
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "Marcus Aurelius",
            Text = "The happiness of your life depends upon the quality of your thoughts."
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenAuthorIsMissing_ReturnsAuthorRequiredError(string? author)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = author!,
            Text = "A perfectly valid quote."
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author")
            .WhoseValue.Should().Equal("Author is required.");
        errors.Should().NotContainKey("Text");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(101)]
    public void Validate_WhenAuthorLengthIsOutOfRange_ReturnsAuthorLengthError(int authorLength)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = new string('a', authorLength),
            Text = "A perfectly valid quote."
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author")
            .WhoseValue.Should().ContainSingle()
            .Which.Should().Contain("minimum length of 2 and a maximum length of 100");
        errors.Should().NotContainKey("Text");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(100)]
    public void Validate_WhenAuthorLengthIsAtBoundary_ReturnsNoErrors(int authorLength)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = new string('a', authorLength),
            Text = "A perfectly valid quote."
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenTextIsMissing_ReturnsTextRequiredError(string? text)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "Seneca",
            Text = text!
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().ContainKey("Text")
            .WhoseValue.Should().Equal("Quote text is required.");
        errors.Should().NotContainKey("Author");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1001)]
    public void Validate_WhenTextLengthIsOutOfRange_ReturnsTextLengthError(int textLength)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "Seneca",
            Text = new string('t', textLength)
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().ContainKey("Text")
            .WhoseValue.Should().ContainSingle()
            .Which.Should().Contain("minimum length of 5 and a maximum length of 1000");
        errors.Should().NotContainKey("Author");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1000)]
    public void Validate_WhenTextLengthIsAtBoundary_ReturnsNoErrors(int textLength)
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "Seneca",
            Text = new string('t', textLength)
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_WhenAuthorAndTextAreBothInvalid_ReturnsErrorsForBothFields()
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "",
            Text = ""
        };

        // Act
        var errors = CreateQuoteRequestValidator.Validate(request);

        // Assert
        errors.Keys.Should().BeEquivalentTo("Author", "Text");
    }
}

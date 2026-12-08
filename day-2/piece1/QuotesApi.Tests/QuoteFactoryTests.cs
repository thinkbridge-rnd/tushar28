using QuotesApi.Services;
using QuotesApi.Tests.Fakes;

namespace QuotesApi.Tests;

public class QuoteFactoryTests
{
    [Fact]
    public void Create_ShouldUseTimeFromInjectedClock()
    {
        // Arrange
        var fixedTime = new DateTimeOffset(
            2026, 1, 1, 10, 0, 0, TimeSpan.Zero
        );

        var fakeClock = new FakeClock(fixedTime);

        var factory = new QuoteFactory(fakeClock);

        // Act
        var quote = factory.Create(
            "Practice makes progress.",
            "Tushar"
        );

        // Assert
        Assert.Equal(fixedTime, quote.CreatedAt);
    }
}
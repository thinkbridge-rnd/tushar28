
using System.Net;
using Xunit;

namespace Tests.Authorization.Authorization;

public class QuoteAuthorizationTests
{
    [Fact]
    public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/100");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}

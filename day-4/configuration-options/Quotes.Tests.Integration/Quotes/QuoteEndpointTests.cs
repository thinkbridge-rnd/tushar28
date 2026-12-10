using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs;

namespace Quotes.Tests.Integration.Quotes;

public class QuoteEndpointTests : IntegrationTestBase
{
    private const string OwnerId = "owner-a";

    [Fact]
    public async Task CreateQuote_WithWriteScopeToken_Returns201AndUsesFakeClock()
    {
        // Arrange
        AuthenticateAs(OwnerId);
        var request = new CreateQuoteRequest
        {
            Author = "Marcus Aurelius",
            Text = "The impediment to action advances action."
        };

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
        created!.Author.Should().Be("Marcus Aurelius");
        created.CreatedAt.Should().Be(Factory.Clock.UtcNow);

        // The Location header points at the public GET-by-id endpoint.
        Client.DefaultRequestHeaders.Authorization = null;
        var fetched = await Client.GetFromJsonAsync<QuoteResponse>(response.Headers.Location);
        fetched.Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task CreateQuote_WithoutToken_Returns401()
    {
        // Arrange
        var request = new CreateQuoteRequest
        {
            Author = "Marcus Aurelius",
            Text = "The impediment to action advances action."
        };

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateQuote_WithTokenMissingWriteScope_Returns403()
    {
        // Arrange
        AuthenticateAs(OwnerId, scope: "quotes.read");
        var request = new CreateQuoteRequest
        {
            Author = "Marcus Aurelius",
            Text = "The impediment to action advances action."
        };

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateQuote_WithInvalidBody_Returns400ValidationProblemDetails()
    {
        // Arrange
        AuthenticateAs(OwnerId);
        var request = new CreateQuoteRequest { Author = "", Text = "abc" };

        // Act
        var response = await Client.PostAsJsonAsync("/api/quotes", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType
            .Should().Be("application/problem+json");

        var problem = await response.Content
            .ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Status.Should().Be(400);
        problem.Errors.Should().ContainKey("Author")
            .WhoseValue.Should().Equal("Author is required.");
        problem.Errors.Should().ContainKey("Text");

        await WithDbContextAsync(async db =>
            (await db.Quotes.CountAsync()).Should().Be(0));
    }

    [Fact]
    public async Task GetQuotes_WithToken_ReturnsRequestedPageNewestFirst()
    {
        // Arrange
        var now = Factory.Clock.UtcNow;
        await SeedQuoteAsync(OwnerId, author: "Oldest", createdAt: now.AddHours(-2));
        await SeedQuoteAsync(OwnerId, author: "Middle", createdAt: now.AddHours(-1));
        await SeedQuoteAsync(OwnerId, author: "Newest", createdAt: now);
        AuthenticateAs(OwnerId);

        // Act
        var response = await Client.GetAsync("/api/quotes?page=1&size=2");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var quotes = await response.Content.ReadFromJsonAsync<List<QuoteResponse>>();
        quotes!.Select(q => q.Author).Should().Equal("Newest", "Middle");
    }

    [Fact]
    public async Task GetQuoteById_WhenQuoteDoesNotExist_Returns404()
    {
        // Arrange: fresh, empty database; endpoint is public.

        // Act
        var response = await Client.GetAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_ByOwner_Returns204AndRemovesQuote()
    {
        // Arrange
        var quote = await SeedQuoteAsync(OwnerId);
        AuthenticateAs(OwnerId);

        // Act
        var response = await Client.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var fetch = await Client.GetAsync($"/api/quotes/{quote.Id}");
        fetch.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_ByAnotherUser_Returns403AndKeepsQuote()
    {
        // Arrange
        var quote = await SeedQuoteAsync(OwnerId);
        AuthenticateAs("owner-b");

        // Act
        var response = await Client.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await WithDbContextAsync(async db =>
            (await db.Quotes.AnyAsync(q => q.Id == quote.Id)).Should().BeTrue());
    }
}

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.SqlServer.Infrastructure;
using QuotesApi.DTOs;

namespace Quotes.Tests.Integration.SqlServer.Smoke;

/// <summary>
/// The main quote flows, end to end over HTTP, on SQL Server.
/// </summary>
public class QuoteSmokeTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    private const string OwnerId = "owner-a";

    [Fact]
    public async Task CreateThenGetById_ReturnsTheSameQuote()
    {
        // Arrange
        AuthenticateAs(OwnerId);
        var request = new CreateQuoteRequest
        {
            Author = "Marcus Aurelius",
            Text = "The impediment to action advances action."
        };

        // Act
        var create = await Client.PostAsJsonAsync("/api/quotes", request);

        // Assert
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await create.Content.ReadFromJsonAsync<QuoteResponse>();

        var fetched = await Client.GetFromJsonAsync<QuoteResponse>(create.Headers.Location);
        fetched.Should().BeEquivalentTo(created);
        fetched!.CreatedAt.Should().Be(Factory.Clock.UtcNow);
    }

    [Fact]
    public async Task GetQuotes_ReturnsRequestedPageNewestFirst()
    {
        // Arrange
        var now = Factory.Clock.UtcNow;
        await SeedQuoteAsync(OwnerId, author: "Oldest", createdAt: now.AddHours(-2));
        await SeedQuoteAsync(OwnerId, author: "Middle", createdAt: now.AddHours(-1));
        await SeedQuoteAsync(OwnerId, author: "Newest", createdAt: now);
        AuthenticateAs(OwnerId);

        // Act: SQL Server pages with OFFSET ... FETCH, SQLite with LIMIT ... OFFSET.
        var page1 = await Client.GetFromJsonAsync<List<QuoteResponse>>("/api/quotes?page=1&size=2");
        var page2 = await Client.GetFromJsonAsync<List<QuoteResponse>>("/api/quotes?page=2&size=2");

        // Assert
        page1!.Select(q => q.Author).Should().Equal("Newest", "Middle");
        page2!.Select(q => q.Author).Should().Equal("Oldest");
    }

    [Fact]
    public async Task DeleteQuote_ByOwner_Returns204AndRemovesRow()
    {
        // Arrange
        var quote = await SeedQuoteAsync(OwnerId);
        AuthenticateAs(OwnerId);

        // Act
        var response = await Client.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbContextAsync(async db =>
            (await db.Quotes.AnyAsync(q => q.Id == quote.Id)).Should().BeFalse());
    }
}

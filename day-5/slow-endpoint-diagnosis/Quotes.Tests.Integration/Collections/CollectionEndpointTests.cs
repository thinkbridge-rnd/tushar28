using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs.Collections;

namespace Quotes.Tests.Integration.Collections;

public class CollectionEndpointTests : IntegrationTestBase
{
    [Fact]
    public async Task Collection_CreateAddListRemove_EnforcesNoDuplicateItems()
    {
        // Arrange
        var quote = await SeedQuoteAsync("owner-a");

        var create = await Client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Stoics", OwnerId: 1));
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var collection = await create.Content.ReadFromJsonAsync<CollectionDto>();
        var itemsUrl = $"/api/collections/{collection!.Id}/items";

        var add = await Client.PostAsJsonAsync(itemsUrl, new AddCollectionItemRequest(quote.Id));
        add.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Act: add the same quote a second time.
        var duplicate = await Client.PostAsJsonAsync(itemsUrl, new AddCollectionItemRequest(quote.Id));

        // Assert: domain rule surfaces as a ValidationProblem.
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await duplicate.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Errors["quoteId"].Should().Equal("This quote already exists in the collection.");

        var listed = await Client.GetFromJsonAsync<List<CollectionDto>>("/api/collections");
        listed.Should().ContainSingle()
            .Which.Items.Should().ContainSingle(i => i.QuoteId == quote.Id);

        var remove = await Client.DeleteAsync($"{itemsUrl}/{quote.Id}");
        remove.StatusCode.Should().Be(HttpStatusCode.NoContent);

        listed = await Client.GetFromJsonAsync<List<CollectionDto>>("/api/collections");
        listed!.Single().Items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetById_ReturnsQuotesInTheOrderTheyWereAdded()
    {
        // Arrange
        var first = await SeedQuoteAsync("owner-a", author: "Seneca");
        var second = await SeedQuoteAsync("owner-a", author: "Epictetus");
        var third = await SeedQuoteAsync("owner-a", author: "Marcus Aurelius");

        var create = await Client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Stoics", OwnerId: 1));
        var collection = await create.Content.ReadFromJsonAsync<CollectionDto>();
        var itemsUrl = $"/api/collections/{collection!.Id}/items";

        foreach (var quote in new[] { second, third, first })
        {
            (await Client.PostAsJsonAsync(itemsUrl, new AddCollectionItemRequest(quote.Id)))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        // Act
        var details = await Client.GetFromJsonAsync<CollectionDetailsResponse>(
            $"/api/collections/{collection.Id}");

        // Assert
        details!.Name.Should().Be("Stoics");
        details.Quotes.Select(q => q.Author)
            .Should().Equal("Epictetus", "Marcus Aurelius", "Seneca");
        details.Quotes.Should().OnlyContain(q => q.Text == first.Text);
    }

    [Fact]
    public async Task GetById_UnknownCollection_Returns404()
    {
        var response = await Client.GetAsync("/api/collections/999");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private sealed record CollectionDto(int Id, string Name, int OwnerId, List<ItemDto> Items);

    private sealed record ItemDto(int QuoteId);
}

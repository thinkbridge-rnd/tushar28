using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Quotes.Tests.Integration.SqlServer.Infrastructure;
using QuotesApi.DTOs.Collections;

namespace Quotes.Tests.Integration.SqlServer.Smoke;

/// <summary>CollectionItems' composite key behaves differently on SQLite and SQL Server.</summary>
public class CollectionSmokeTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [Fact]
    public async Task Collection_CreateAddListRemove_Works()
    {
        var quote = await SeedQuoteAsync("owner-a");

        var create = await Client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Stoics", OwnerId: 1));
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var collection = await create.Content.ReadFromJsonAsync<CollectionDto>();
        var itemsUrl = $"/api/collections/{collection!.Id}/items";

        var add = await Client.PostAsJsonAsync(itemsUrl, new AddCollectionItemRequest(quote.Id));

        add.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var listed = await Client.GetFromJsonAsync<List<CollectionDto>>("/api/collections");
        listed.Should().ContainSingle()
            .Which.Items.Should().ContainSingle(i => i.QuoteId == quote.Id);

        var remove = await Client.DeleteAsync($"{itemsUrl}/{quote.Id}");
        remove.StatusCode.Should().Be(HttpStatusCode.NoContent);

        listed = await Client.GetFromJsonAsync<List<CollectionDto>>("/api/collections");
        listed!.Single().Items.Should().BeEmpty();
    }

    private sealed record CollectionDto(int Id, string Name, int OwnerId, List<ItemDto> Items);

    private sealed record ItemDto(int QuoteId);
}

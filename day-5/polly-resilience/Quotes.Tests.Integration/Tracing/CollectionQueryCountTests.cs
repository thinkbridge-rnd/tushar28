using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs.Collections;

namespace Quotes.Tests.Integration.Tracing;

public class CollectionQueryCountTests : IntegrationTestBase
{
    private const int ItemCount = 20;

    private readonly CollectingProcessor _spans = new();
    private readonly HttpClient _client;

    public CollectionQueryCountTests()
    {
        _client = Factory
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                    services.ConfigureOpenTelemetryTracerProvider(tracing =>
                        tracing.AddProcessor(_spans))))
            .CreateClient();
    }

    [Fact]
    public async Task GetById_LoadsAllQuotesInOneQuery()
    {
        var create = await _client.PostAsJsonAsync(
            "/api/collections", new CreateCollectionRequest("Stoics", OwnerId: 1));
        var collection = await create.Content.ReadFromJsonAsync<CollectionDto>();

        for (var i = 0; i < ItemCount; i++)
        {
            var quote = await SeedQuoteAsync("owner-a");
            var add = await _client.PostAsJsonAsync(
                $"/api/collections/{collection!.Id}/items",
                new AddCollectionItemRequest(quote.Id));
            add.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var traceId = ActivityTraceId.CreateRandom();
        var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/collections/{collection!.Id}");
        request.Headers.Add(
            "traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var details = await response.Content.ReadFromJsonAsync<CollectionDetailsResponse>();
        details!.Quotes.Should().HaveCount(ItemCount);

        var trace = _spans.Ended.Where(s => s.TraceId == traceId).ToList();

        var load = trace.Should()
            .ContainSingle(s => s.OperationName == "load-collection-quotes")
            .Which;

        load.GetTagItem("collection.item_count").Should().Be(ItemCount);

        // Direct children only: parallel test hosts each re-record the query as a nested span.
        trace.Where(s =>
                s.ParentSpanId == load.SpanId &&
                s.Source.Name.Contains("EntityFrameworkCore"))
            .Should().ContainSingle("all the collection's quotes load in one query, not one per item");
    }

    private sealed record CollectionDto(int Id);

    private sealed class CollectingProcessor : BaseProcessor<Activity>
    {
        public ConcurrentQueue<Activity> Ended { get; } = new();

        public override void OnEnd(Activity data) => Ended.Enqueue(data);
    }
}

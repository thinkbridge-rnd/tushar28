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

/// <summary>
/// Guards the Day 5 N+1 fix with the same evidence the trace gave:
/// the EF Core spans directly under the load-collection-quotes span.
/// Before the fix there was one per item; now there must be exactly one.
/// </summary>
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
        // Arrange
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

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var details = await response.Content.ReadFromJsonAsync<CollectionDetailsResponse>();
        details!.Quotes.Should().HaveCount(ItemCount);

        var trace = _spans.Ended.Where(s => s.TraceId == traceId).ToList();

        var load = trace.Should()
            .ContainSingle(s => s.OperationName == "load-collection-quotes")
            .Which;

        load.GetTagItem("collection.item_count").Should().Be(ItemCount);

        // Only direct children: every test host running in parallel has its
        // own EF Core instrumentation, and each one records the same query
        // again, nested under the first span. Direct children count queries.
        trace.Where(s =>
                s.ParentSpanId == load.SpanId &&
                s.Source.Name.Contains("EntityFrameworkCore"))
            .Should().ContainSingle("all the collection's quotes load in one query, not one per item");
    }

    private sealed record CollectionDto(int Id);

    /// <summary>Collects every finished span; safe across parallel test hosts.</summary>
    private sealed class CollectingProcessor : BaseProcessor<Activity>
    {
        public ConcurrentQueue<Activity> Ended { get; } = new();

        public override void OnEnd(Activity data) => Ended.Enqueue(data);
    }
}

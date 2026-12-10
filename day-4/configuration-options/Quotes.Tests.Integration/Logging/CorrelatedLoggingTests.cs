using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Middleware;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration.Logging;

/// <summary>
/// Runs requests through the real pipeline and captures the Serilog events
/// it writes. Program.cs reads sinks from DI (ReadFrom.Services), so a sink
/// registered here receives everything the configured console sink does.
/// </summary>
public class CorrelatedLoggingTests : IntegrationTestBase
{
    private readonly CollectingSink _sink = new();
    private readonly HttpClient _client;

    public CorrelatedLoggingTests()
    {
        _client = Factory
            .WithWebHostBuilder(builder =>
            {
                // The base factory logs only warnings; the request summary is Information.
                builder.UseSetting("Serilog:MinimumLevel:Default", "Information");
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<ILogEventSink>(_sink));
            })
            .CreateClient();
    }

    [Fact]
    public async Task EveryLogLineOfOneRequest_SharesOneTraceId()
    {
        var response = await _client.GetAsync("/api/quotes/99999");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var requestEvents = EventsFor("/api/quotes/99999");

        // The endpoint's own warning and the request summary line, at least.
        requestEvents.Select(e => e.MessageTemplate.Text).Should()
            .Contain("Quote {QuoteId} was not found")
            .And.Contain(t => t.StartsWith("HTTP {RequestMethod} {RequestPath}"));

        requestEvents.Select(TraceIdOf).Distinct().Should().ContainSingle()
            .Which.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task TwoRequests_GetDifferentTraceIds()
    {
        await _client.GetAsync("/api/quotes/1001");
        await _client.GetAsync("/api/quotes/1002");

        var first = EventsFor("/api/quotes/1001").Select(TraceIdOf).Distinct().Single();
        var second = EventsFor("/api/quotes/1002").Select(TraceIdOf).Distinct().Single();

        first.Should().NotBe(second);
    }

    [Fact]
    public async Task EndpointLogs_AreStructured_NotInterpolated()
    {
        await _client.GetAsync("/api/quotes/99999");

        var notFound = _sink.Events.Single(e =>
            e.MessageTemplate.Text == "Quote {QuoteId} was not found");

        // The id is a searchable property, not just text baked into the message.
        notFound.Properties["QuoteId"].Should().BeOfType<ScalarValue>()
            .Which.Value.Should().Be(99999);
    }

    private List<LogEvent> EventsFor(string requestPath) =>
        _sink.Events
            .Where(e => e.Properties.TryGetValue("RequestPath", out var path)
                && path is ScalarValue { Value: string p }
                && p == requestPath)
            .ToList();

    private static string? TraceIdOf(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue(TraceIdLogContextMiddleware.PropertyName, out var value)
            ? (value as ScalarValue)?.Value?.ToString()
            : null;

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IReadOnlyCollection<LogEvent> Events => _events.ToArray();

        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }
}

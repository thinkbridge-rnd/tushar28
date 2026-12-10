using System.Diagnostics;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Unit.Middleware;

public class TraceIdLogContextMiddlewareTests
{
    private readonly CollectingSink _sink = new();
    private readonly Serilog.ILogger _logger;

    public TraceIdLogContextMiddlewareTests()
    {
        _logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(_sink)
            .CreateLogger();

        // Activity.Current flows between tests on the same async context;
        // each test sets up the Activity it needs.
        Activity.Current = null;
    }

    [Fact]
    public async Task InvokeAsync_LogsWrittenDuringTheRequest_CarryTheTraceId()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-123" };

        await TraceIdLogContextMiddleware.InvokeAsync(context, async _ =>
        {
            _logger.Information("Before the first await");
            await Task.Yield();
            _logger.Information("After the first await");
        });

        _sink.Events.Should().HaveCount(2);
        _sink.Events.Should().AllSatisfy(e => TraceIdOf(e).Should().Be("trace-123"));
    }

    [Fact]
    public async Task InvokeAsync_WithCurrentActivity_UsesItsW3CTraceIdEverywhere()
    {
        using var activity = new Activity("request")
            .SetIdFormat(ActivityIdFormat.W3C)
            .Start();
        var expected = activity.TraceId.ToHexString();
        var context = new DefaultHttpContext { TraceIdentifier = "0HN000:00000001" };

        await TraceIdLogContextMiddleware.InvokeAsync(context, _ =>
        {
            _logger.Information("Inside the request");
            return Task.CompletedTask;
        });

        // The id returned to clients (ExceptionMiddleware's "traceId")
        // matches the id on the log lines.
        context.TraceIdentifier.Should().Be(expected);
        TraceIdOf(_sink.Events.Single()).Should().Be(expected);
    }

    [Fact]
    public async Task InvokeAsync_AfterTheRequest_RemovesTheTraceId()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-123" };

        await TraceIdLogContextMiddleware.InvokeAsync(context, _ => Task.CompletedTask);
        _logger.Information("Outside any request");

        _sink.Events.Single().Properties.Should().NotContainKey(
            TraceIdLogContextMiddleware.PropertyName);
    }

    private static string TraceIdOf(LogEvent logEvent) =>
        ((ScalarValue)logEvent.Properties[TraceIdLogContextMiddleware.PropertyName])
            .Value!.ToString()!;

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}

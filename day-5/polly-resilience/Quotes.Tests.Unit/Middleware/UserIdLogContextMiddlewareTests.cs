using System.Diagnostics;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Unit.Middleware;

public class UserIdLogContextMiddlewareTests
{
    private const string ObjectIdClaimType =
        "http://schemas.microsoft.com/identity/claims/objectidentifier";

    private readonly CollectingSink _sink = new();
    private readonly Serilog.ILogger _logger;

    public UserIdLogContextMiddlewareTests()
    {
        _logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(_sink)
            .CreateLogger();

        Activity.Current = null;
    }

    [Fact]
    public async Task InvokeAsync_EntraUser_LogsCarryTheObjectId()
    {
        var context = ContextFor(new Claim(ObjectIdClaimType, "oid-123"));

        await RunRequestAsync(context);

        UserIdOf(_sink.Events.Single()).Should().Be("oid-123");
    }

    [Fact]
    public async Task InvokeAsync_CustomJwtUser_FallsBackToNameIdentifier()
    {
        // JwtBearer maps the custom token's "sub" claim to NameIdentifier.
        var context = ContextFor(new Claim(ClaimTypes.NameIdentifier, "42"));

        await RunRequestAsync(context);

        UserIdOf(_sink.Events.Single()).Should().Be("42");
    }

    [Fact]
    public async Task InvokeAsync_Anonymous_AddsNoUserId()
    {
        var context = new DefaultHttpContext();

        await RunRequestAsync(context);

        _sink.Events.Single().Properties.Should()
            .NotContainKey(UserIdLogContextMiddleware.PropertyName);
    }

    [Fact]
    public async Task InvokeAsync_TagsTheRequestSpanWithTheUserId()
    {
        using var activity = new Activity("request").Start();
        var context = ContextFor(new Claim(ObjectIdClaimType, "oid-123"));

        await UserIdLogContextMiddleware.InvokeAsync(context, _ => Task.CompletedTask);

        activity.GetTagItem(UserIdLogContextMiddleware.SpanTagName).Should().Be("oid-123");
    }

    [Fact]
    public async Task InvokeAsync_AfterTheRequest_RemovesTheUserId()
    {
        var context = ContextFor(new Claim(ObjectIdClaimType, "oid-123"));

        await UserIdLogContextMiddleware.InvokeAsync(context, _ => Task.CompletedTask);
        _logger.Information("Outside any request");

        _sink.Events.Single().Properties.Should()
            .NotContainKey(UserIdLogContextMiddleware.PropertyName);
    }

    private Task RunRequestAsync(HttpContext context) =>
        UserIdLogContextMiddleware.InvokeAsync(context, async _ =>
        {
            await Task.Yield();
            _logger.Information("Inside the request");
        });

    private static DefaultHttpContext ContextFor(params Claim[] claims) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")) };

    private static string UserIdOf(LogEvent logEvent) =>
        ((ScalarValue)logEvent.Properties[UserIdLogContextMiddleware.PropertyName])
            .Value!.ToString()!;

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}

using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Middleware;

namespace Quotes.Tests.Unit.Middleware;

public class ExceptionMiddlewareTests
{
    private static ExceptionMiddleware Create(RequestDelegate next) =>
        new(next, NullLogger<ExceptionMiddleware>.Instance);

    private static DefaultHttpContext NewContext()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-123" };
        context.Request.Method = "GET";
        context.Request.Path = "/api/quotes/1";
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Fact]
    public async Task InvokeAsync_WhenNextSucceeds_LeavesResponseUntouched()
    {
        var context = NewContext();
        var middleware = Create(ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status204NoContent);
        context.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_Returns500ProblemDetailsWithoutLeakingTheException()
    {
        var context = NewContext();
        var middleware = Create(_ =>
            throw new InvalidOperationException("Server=prod-db;Password=hunter2"));

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.ContentType.Should().StartWith("application/problem+json");

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();

        // Internal details (connection strings, stack traces) must never reach the client.
        body.Should().NotContain("hunter2").And.NotContain("prod-db");

        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("status").GetInt32().Should().Be(500);
        json.RootElement.GetProperty("title").GetString().Should().Be("An unexpected error occurred.");
        json.RootElement.GetProperty("instance").GetString().Should().Be("/api/quotes/1");
        json.RootElement.GetProperty("traceId").GetString().Should().Be("trace-123");
    }

    // Once headers are sent the status code can no longer change, so the
    // middleware must rethrow and let the server abort the response.
    [Fact]
    public async Task InvokeAsync_WhenResponseHasAlreadyStarted_Rethrows()
    {
        var context = NewContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var middleware = Create(_ => throw new InvalidOperationException("boom"));

        var act = () => middleware.InvokeAsync(context);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}

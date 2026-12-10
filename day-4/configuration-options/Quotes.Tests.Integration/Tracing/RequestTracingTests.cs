using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs.Auth;
using QuotesApi.Telemetry;

namespace Quotes.Tests.Integration.Tracing;

/// <summary>
/// Runs a refresh through the real pipeline and checks the spans the app
/// produces. Every tracer provider in the process sees every span, so each
/// test sends its own W3C traceparent and only looks at spans in that trace.
/// </summary>
public class RequestTracingTests : IntegrationTestBase
{
    private const string Email = "reader@test.local";
    private const string Password = "Correct-Horse-Battery-1!";

    private readonly CollectingProcessor _spans = new();
    private readonly HttpClient _client;

    public RequestTracingTests()
    {
        _client = Factory
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                    services.ConfigureOpenTelemetryTracerProvider(tracing =>
                        tracing.AddProcessor(_spans))))
            .CreateClient();
    }

    [Fact]
    public async Task Refresh_ExportsRotateSpan_UnderRequestSpan_WithEfQueriesInside()
    {
        // Arrange
        await SeedUserAsync(Email, Password);

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(Email, Password));
        var tokens = await login.Content.ReadFromJsonAsync<LoginResponse>();

        var traceId = ActivityTraceId.CreateRandom();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
        {
            Content = JsonContent.Create(new RefreshRequest(tokens!.RefreshToken))
        };
        request.Headers.Add(
            "traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var trace = SpansIn(traceId);

        var rotate = trace.Should()
            .ContainSingle(s => s.OperationName == "rotate-refresh-token")
            .Which;

        rotate.Source.Name.Should().Be(QuotesApiTelemetry.SourceName);
        rotate.GetTagItem("user.id").Should().Be(1);
        rotate.GetTagItem("refresh_token.state").Should().Be("Active");

        // The custom span sits inside the request's server span...
        rotate.Parent.Should().NotBeNull();
        rotate.Parent!.Kind.Should().Be(ActivityKind.Server);

        // ...and the EF Core queries it runs are its children.
        trace.Where(s => s.ParentSpanId == rotate.SpanId)
            .Should().Contain(s => s.Source.Name.Contains("EntityFrameworkCore"));
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_ExportsRotateSpanWithoutUserId()
    {
        var traceId = ActivityTraceId.CreateRandom();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
        {
            Content = JsonContent.Create(new RefreshRequest("not-a-token-we-ever-issued"))
        };
        request.Headers.Add(
            "traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var rotate = SpansIn(traceId).Should()
            .ContainSingle(s => s.OperationName == "rotate-refresh-token")
            .Which;

        rotate.GetTagItem("user.id").Should().BeNull();
    }

    private List<Activity> SpansIn(ActivityTraceId traceId) =>
        _spans.Ended.Where(s => s.TraceId == traceId).ToList();

    /// <summary>Collects every finished span; safe across parallel test hosts.</summary>
    private sealed class CollectingProcessor : BaseProcessor<Activity>
    {
        public ConcurrentQueue<Activity> Ended { get; } = new();

        public override void OnEnd(Activity data) => Ended.Enqueue(data);
    }
}

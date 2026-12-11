using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using QuotesApi.Extensions;
using Xunit.Abstractions;

namespace Quotes.Tests.Unit.Resilience;

/// <summary>
/// Runs the real "entra-id" client and resilience handler against a fake primary
/// handler that fails on purpose. Delays are shortened so the tests run fast.
/// </summary>
public class ResilientHttpClientTests(ITestOutputHelper output)
{
    private const string MetadataUrl =
        "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration";

    private readonly ListLoggerProvider _logs = new(output);

    [Fact]
    public async Task TransientFailures_AreRetried_AndEachRetryIsLogged()
    {
        var handler = new ScriptedHandler(
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.OK);
        var client = CreateClient(handler);

        var response = await client.GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(3);
        RetryLogs().Should().HaveCount(2);
        RetryLogs()[0].Should().Contain("retry 1 of 3").And.Contain("HTTP 503 ServiceUnavailable");
        RetryLogs()[1].Should().Contain("retry 2 of 3");
    }

    [Fact]
    public async Task NetworkErrors_AreRetried()
    {
        var handler = new ScriptedHandler(new HttpRequestException("Connection refused"), HttpStatusCode.OK);
        var client = CreateClient(handler);

        var response = await client.GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RetryLogs().Should().ContainSingle()
            .Which.Should().Contain("HttpRequestException: Connection refused");
    }

    [Fact]
    public async Task WhenEveryRetryFails_TheFailureReachesTheCaller()
    {
        var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable);
        var client = CreateClient(handler);

        var response = await client.GetAsync(MetadataUrl);

        // 1 call + 3 retries, then the last 503 is returned, not swallowed.
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(4);
        RetryLogs().Should().HaveCount(3);
    }

    [Fact]
    public async Task ClientErrors_AreNotRetried()
    {
        var handler = new ScriptedHandler(HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var response = await client.GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        handler.Calls.Should().Be(1);
        RetryLogs().Should().BeEmpty();
    }

    [Fact]
    public async Task CircuitOpens_AtHalfFailures_AndThenFailsFast()
    {
        var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable);
        var client = CreateClient(handler, ("HttpResilience:MinimumThroughput", "4"));

        // 1 call + 3 retries = 4 failures: minimum throughput reached at a 100% failure ratio.
        // The circuit opens on the last attempt, so this call still returns its 503.
        var first = await client.GetAsync(MetadataUrl);
        first.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(4);
        _logs.Messages.Should().Contain(m => m.Contains("circuit opened"));

        // The next call fails fast: nothing is sent to the service, and nothing is retried.
        var next = () => client.GetAsync(MetadataUrl);
        await next.Should().ThrowAsync<BrokenCircuitException>();
        handler.Calls.Should().Be(4, "an open circuit sends nothing to the service");
    }

    [Fact]
    public async Task SlowAttempts_TimeOut_AndAreRetried()
    {
        var handler = new ScriptedHandler(TimeSpan.FromSeconds(5), HttpStatusCode.OK);
        var client = CreateClient(handler, ("HttpResilience:AttemptTimeout", "00:00:00.200"));

        var response = await client.GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _logs.Messages.Should().Contain(m => m.Contains("attempt timed out after 00:00:00.2"));
        RetryLogs().Should().ContainSingle().Which.Should().Contain("TimeoutRejectedException");
    }

    [Fact]
    public async Task TotalTimeout_StopsTheWholeCall()
    {
        var handler = new ScriptedHandler(TimeSpan.FromSeconds(5));
        var client = CreateClient(handler,
            ("HttpResilience:AttemptTimeout", "00:00:00.200"),
            ("HttpResilience:TotalTimeout", "00:00:00.500"));

        var act = () => client.GetAsync(MetadataUrl);

        await act.Should().ThrowAsync<TimeoutRejectedException>();
        _logs.Messages.Should().Contain(m => m.Contains("gave up after the total timeout"));
    }

    private HttpClient CreateClient(HttpMessageHandler primary, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["HttpResilience:RetryBaseDelay"] = "00:00:00.010"
            })
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_logs));
        services
            .AddEntraIdHttpClient(configuration)
            .ConfigurePrimaryHttpMessageHandler(() => primary);

        return services.BuildServiceProvider()
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(ResilientHttpClientExtensions.EntraIdClient);
    }

    private List<string> RetryLogs() =>
        _logs.Messages.Where(m => m.Contains(": retry ")).ToList();

    /// <summary>Plays one step per call: a status code, an exception or a delay. The last step repeats.</summary>
    private sealed class ScriptedHandler(params object[] steps) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => _calls;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _calls);
            var step = steps[Math.Min(call, steps.Length) - 1];

            switch (step)
            {
                case Exception exception:
                    throw exception;
                case TimeSpan delay:
                    await Task.Delay(delay, cancellationToken);
                    return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
                default:
                    return new HttpResponseMessage((HttpStatusCode)step) { RequestMessage = request };
            }
        }
    }

    /// <summary>Keeps messages from the resilience logger and echoes them to the test output.</summary>
    private sealed class ListLoggerProvider(ITestOutputHelper output) : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();
        private readonly ITestOutputHelper _output = output;

        public IReadOnlyList<string> Messages => _messages.ToList();

        public ILogger CreateLogger(string categoryName) =>
            categoryName == ResilientHttpClientExtensions.LoggerCategory
                ? new ListLogger(this)
                : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Dispose() { }

        private sealed class ListLogger(ListLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                provider._messages.Enqueue(message);
                provider._output.WriteLine($"[{logLevel}] {message}");
            }
        }
    }
}

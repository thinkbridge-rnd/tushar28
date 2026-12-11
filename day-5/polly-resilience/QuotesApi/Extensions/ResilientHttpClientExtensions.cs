using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using QuotesApi.Options;

namespace QuotesApi.Extensions;

public static class ResilientHttpClientExtensions
{
    /// <summary>Client the Entra ID JwtBearer scheme uses for OIDC metadata and signing keys.</summary>
    public const string EntraIdClient = "entra-id";

    public const string LoggerCategory = "QuotesApi.Resilience";

    public static IHttpClientBuilder AddEntraIdHttpClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<HttpResilienceOptions>()
            .Bind(configuration.GetSection(HttpResilienceOptions.SectionName));

        var client = services.AddHttpClient(EntraIdClient, http =>
        {
            // The resilience handler owns timeouts; HttpClient's own 100 s limit must not cut it short.
            http.Timeout = Timeout.InfiniteTimeSpan;
        });

        client.AddDefaultResilienceHandler();

        return client;
    }

    /// <summary>
    /// Outermost first: total timeout → retry → circuit breaker → attempt timeout.
    /// Every retry, timeout and circuit change is logged; a call that still fails
    /// after the last retry returns its error response or throws to the caller.
    /// </summary>
    public static IHttpResiliencePipelineBuilder AddDefaultResilienceHandler(
        this IHttpClientBuilder client)
    {
        return client.AddResilienceHandler("default", (pipeline, context) =>
        {
            var options = context.ServiceProvider
                .GetRequiredService<IOptions<HttpResilienceOptions>>().Value;
            var logger = context.ServiceProvider
                .GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
            var clientName = client.Name;

            pipeline
                .AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Name = "total-timeout",
                    Timeout = options.TotalTimeout,
                    OnTimeout = args =>
                    {
                        logger.LogError(
                            "{Client}: call gave up after the total timeout of {Timeout}",
                            clientName, args.Timeout);
                        return default;
                    }
                })
                .AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = options.MaxRetryAttempts,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = options.RetryBaseDelay,
                    OnRetry = args =>
                    {
                        logger.LogWarning(
                            "{Client}: retry {RetryNumber} of {MaxRetries} for {Method} {Uri} in {DelayMs} ms after {Outcome}",
                            clientName,
                            args.AttemptNumber + 1,
                            options.MaxRetryAttempts,
                            args.Context.GetRequestMessage()?.Method,
                            args.Context.GetRequestMessage()?.RequestUri,
                            (int)args.RetryDelay.TotalMilliseconds,
                            Describe(args.Outcome));
                        return default;
                    }
                })
                .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = options.FailureRatio,
                    SamplingDuration = options.SamplingDuration,
                    MinimumThroughput = options.MinimumThroughput,
                    BreakDuration = options.BreakDuration,
                    OnOpened = args =>
                    {
                        logger.LogError(
                            "{Client}: circuit opened for {BreakDuration} after {Outcome}",
                            clientName, args.BreakDuration, Describe(args.Outcome));
                        return default;
                    },
                    OnHalfOpened = _ =>
                    {
                        logger.LogInformation("{Client}: circuit half-open, trying one call", clientName);
                        return default;
                    },
                    OnClosed = _ =>
                    {
                        logger.LogInformation("{Client}: circuit closed", clientName);
                        return default;
                    }
                })
                .AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Name = "attempt-timeout",
                    Timeout = options.AttemptTimeout,
                    OnTimeout = args =>
                    {
                        logger.LogWarning(
                            "{Client}: attempt timed out after {Timeout}",
                            clientName, args.Timeout);
                        return default;
                    }
                });
        });
    }

    private static string Describe(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is { } exception
            ? $"{exception.GetType().Name}: {exception.Message}"
            : $"HTTP {(int)outcome.Result!.StatusCode} {outcome.Result.StatusCode}";
}

namespace QuotesApi.Options;

/// <summary>Settings for the resilience handler on outbound HttpClients. Defaults suit most services.</summary>
public sealed record HttpResilienceOptions
{
    public const string SectionName = "HttpResilience";

    public int MaxRetryAttempts { get; init; } = 3;

    /// <summary>First retry delay; each later one doubles, with jitter.</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The circuit opens when this share of calls fails within <see cref="SamplingDuration"/>.</summary>
    public double FailureRatio { get; init; } = 0.5;

    public TimeSpan SamplingDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Calls needed in the sampling window before the circuit may open.</summary>
    public int MinimumThroughput { get; init; } = 10;

    public TimeSpan BreakDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Limit for one attempt; a timed-out attempt counts as transient and is retried.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Limit for the whole call, all retries and delays included.</summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(10);
}

namespace QuotesApi.Services;

/// <summary>
/// Abstraction over the current time, so time-dependent logic
/// can be unit-tested with a fixed clock.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }
}

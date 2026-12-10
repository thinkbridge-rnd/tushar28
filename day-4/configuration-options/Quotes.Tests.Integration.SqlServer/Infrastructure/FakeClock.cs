using QuotesApi.Services;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

/// <summary>
/// A clock the test controls. Replaces SystemClock in the test host.
/// </summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }
}

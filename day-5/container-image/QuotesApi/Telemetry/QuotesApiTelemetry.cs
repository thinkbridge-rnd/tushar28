using System.Diagnostics;

namespace QuotesApi.Telemetry;

public static class QuotesApiTelemetry
{
    public const string SourceName = "QuotesApi";

    public static readonly ActivitySource Source = new(SourceName);
}

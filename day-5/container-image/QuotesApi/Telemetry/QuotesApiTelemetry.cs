using System.Diagnostics;

namespace QuotesApi.Telemetry;

/// <summary>
/// The app's own trace source, for spans that automatic instrumentation
/// doesn't cover. Program.cs registers this name with AddSource, so its
/// spans are exported next to the ASP.NET Core, EF Core and HttpClient ones.
/// </summary>
public static class QuotesApiTelemetry
{
    public const string SourceName = "QuotesApi";

    public static readonly ActivitySource Source = new(SourceName);
}

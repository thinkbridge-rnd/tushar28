# Day 4 — OpenTelemetry Tracing

Builds on [serilog-correlation](../serilog-correlation/README.md). Every request
now produces a trace: one span for the request, a child span for each EF Core
query and each outbound HttpClient call, and our own spans where automatic
instrumentation can't see the work.

## Packages

```
OpenTelemetry.Extensions.Hosting
OpenTelemetry.Instrumentation.AspNetCore
OpenTelemetry.Instrumentation.EntityFrameworkCore   (prerelease)
OpenTelemetry.Instrumentation.Http
OpenTelemetry.Exporter.OpenTelemetryProtocol        (for AddOtlpExporter)
```

## Setup

**Program.cs**

```csharp
var exportToOtlp = builder.Configuration.GetValue("Tracing:ExportToOtlp", true);

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("QuotesApi"))
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(QuotesApiTelemetry.SourceName)   // our own spans
            .AddAspNetCoreInstrumentation()
            .AddEntityFrameworkCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (exportToOtlp)
        {
            tracing.AddOtlpExporter();
        }
    });
```

`AddSource` matters: spans from an `ActivitySource` that isn't registered are
never recorded.

The OTLP exporter sends to `http://localhost:4317` by default. Set
`OTEL_EXPORTER_OTLP_ENDPOINT` to send somewhere else. The test hosts set
`Tracing:ExportToOtlp=false`: there's no collector in tests, and without the
switch each test host waits for one on shutdown (the integration suite went
from 7 s to 26 s).

## Custom span

**Telemetry/QuotesApiTelemetry.cs**

```csharp
public static class QuotesApiTelemetry
{
    public const string SourceName = "QuotesApi";
    public static readonly ActivitySource Source = new(SourceName);
}
```

**Services/Auth/AuthService.cs**: refresh-token rotation is several queries
and a transaction, so it gets one span that groups them:

```csharp
using var activity = QuotesApiTelemetry.Source.StartActivity("rotate-refresh-token");
...
activity?.SetTag("user.id", existingToken.UserId);
activity?.SetTag("refresh_token.state", state.ToString());
```

`activity` is `null` when nothing is listening, hence the `?.`.

A refresh then looks like this in the trace view:

```
POST /api/auth/refresh                 (ASP.NET Core)
└── rotate-refresh-token               (QuotesApi)  user.id=1 state=Active
    ├── SELECT RefreshTokens           (EF Core)
    ├── SELECT Users                   (EF Core)
    └── INSERT / UPDATE RefreshTokens  (EF Core)
```

## Logs and traces share one id

No new code needed. `TraceIdLogContextMiddleware` (from serilog-correlation)
already logs `Activity.Current.TraceId`, the same W3C trace id OpenTelemetry
exports. Copy the `[TraceId]` from a console line and search for it in Jaeger.

## See the traces locally

Run either one, then call a few endpoints:

```bash
# Jaeger: UI at http://localhost:16686
docker run --rm -p 16686:16686 -p 4317:4317 jaegertracing/all-in-one

# or the Aspire dashboard: UI at http://localhost:18888
docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard
```

```bash
dotnet run --project QuotesApi
```

## Tests

**Quotes.Tests.Integration/Tracing/RequestTracingTests.cs** runs a refresh
through the real pipeline and checks:

- a `rotate-refresh-token` span from the `QuotesApi` source, tagged with
  `user.id` and `refresh_token.state`
- it is a child of the request's server span
- the EF Core query spans are its children
- an unknown token still gets the span, without `user.id`

Each test sends its own `traceparent` header and only looks at spans in that
trace, because tracer providers in parallel test hosts see each other's spans.

```bash
dotnet test OpenTelemetryTracing.slnx
```

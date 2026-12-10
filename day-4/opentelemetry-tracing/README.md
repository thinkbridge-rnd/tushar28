# Day 4 — OpenTelemetry Tracing

Builds on [serilog-correlation](../serilog-correlation/README.md). Every request
now produces a trace: one span for the request, a child span for each EF Core
query and each outbound HttpClient call, and a custom span where automatic
instrumentation can't see the work.

## OTel setup

**Packages** (QuotesApi.csproj)

```xml
<PackageReference Include="OpenTelemetry.Extensions.Hosting" Version="1.21.0" />
<PackageReference Include="OpenTelemetry.Instrumentation.AspNetCore" Version="1.21.0" />
<PackageReference Include="OpenTelemetry.Instrumentation.EntityFrameworkCore" Version="1.21.0-beta.2" />
<PackageReference Include="OpenTelemetry.Instrumentation.Http" Version="1.21.0" />
<PackageReference Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" Version="1.21.0" />
```

`OpenTelemetry.Exporter.OpenTelemetryProtocol` provides `AddOtlpExporter()`.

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
            tracing.AddOtlpExporter();   // http://localhost:4317 by default
        }
    });
```

**Telemetry/QuotesApiTelemetry.cs**: the app's own trace source

```csharp
public static class QuotesApiTelemetry
{
    public const string SourceName = "QuotesApi";
    public static readonly ActivitySource Source = new(SourceName);
}
```

**Services/Auth/AuthService.cs**: custom span for refresh-token rotation
(several queries in one transaction)

```csharp
using var activity = QuotesApiTelemetry.Source.StartActivity("rotate-refresh-token");
...
activity?.SetTag("user.id", existingToken.UserId);
activity?.SetTag("refresh_token.state", state.ToString());
```

## Trace in Jaeger

`POST /api/auth/refresh`: the request span, the custom `rotate-refresh-token`
span inside it, and its four EF Core queries inside that.

![Jaeger trace of POST /api/auth/refresh with nested spans](docs/jaeger-trace.png)

```
POST /api/auth/refresh          ASP.NET Core   110 ms
└── rotate-refresh-token        QuotesApi      103 ms   user.id=1, refresh_token.state=Active
    ├── main                    EF Core        SELECT RefreshTokens
    ├── main                    EF Core        SELECT Users
    ├── main                    EF Core        UPDATE RefreshTokens   (revoke old token)
    └── main                    EF Core        INSERT RefreshTokens   (replacement)
```

EF Core spans are named after the database, and SQLite's database is `main`.
The SQL is in each span's `db.statement` tag.

## Logs and traces share one id

The Serilog console line for the same request:

```
[11:18:12 INF] [10e2e20980ea080f6f4cc217a325d07a] Serilog.AspNetCore.RequestLoggingMiddleware: HTTP POST /api/auth/refresh responded 200 in 110.1708 ms
```

`10e2e20980ea080f6f4cc217a325d07a` is the trace id in the screenshot. No new
code was needed for this: `TraceIdLogContextMiddleware` (from
serilog-correlation) already logs `Activity.Current.TraceId`, the same W3C
trace id that OpenTelemetry exports.

## Run it locally

```bash
# Jaeger: UI at http://localhost:16686
docker run --rm -p 16686:16686 -p 4317:4317 jaegertracing/all-in-one

# or the Aspire dashboard: UI at http://localhost:18888
docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard

dotnet run --project QuotesApi
```

Then log in and call `POST /api/auth/refresh` with the refresh token, and
open the `QuotesApi` service in the UI. Set `OTEL_EXPORTER_OTLP_ENDPOINT` to
send traces somewhere other than `localhost:4317`.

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

The test hosts set `Tracing:ExportToOtlp=false`. No collector runs in tests,
and without the switch each test host waits for one on shutdown (the
integration suite went from 7 s to 26 s). Spans are still created, just not
sent.

```bash
dotnet test OpenTelemetryTracing.slnx
```

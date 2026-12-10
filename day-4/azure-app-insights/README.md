# Day 4 — Azure Application Insights

Builds on [opentelemetry-tracing](../opentelemetry-tracing/README.md). The same
OpenTelemetry pipeline now also exports traces, metrics and logs to Azure
Application Insights. The connection string is read from Key Vault, and an
alert emails when `POST /api/quotes` gets slow.

No Azure subscription yet? Everything except the email alert can be done
locally: the same three signals also go over OTLP to the .NET Aspire dashboard.
See [Run it locally](#run-it-locally-with-the-aspire-dashboard).

## What changed

| File | Change |
| --- | --- |
| `QuotesApi.csproj` | `Azure.Monitor.OpenTelemetry.AspNetCore`, `Azure.Extensions.AspNetCore.Configuration.Secrets`, `Azure.Identity` |
| `Program.cs` | Key Vault as a configuration source; `UseAzureMonitor()`; Serilog `writeToProviders: true`; `UseUserIdLogContext()`; `UserId` on the request summary line; OTLP export of metrics and logs, not only traces |
| `Middleware/UserIdLogContextMiddleware.cs` | Adds `UserId` to every log line of an authenticated request and `enduser.id` to its span |
| `appsettings.json` | `KeyVault:Uri` (not a secret; empty = no vault); `Tracing:ExportToOtlp` renamed `Telemetry:ExportToOtlp`, as it now covers all three signals |
| `infra/provision.sh` | Creates all the Azure resources, the secret and the alert |
| Test factories | Force `KeyVault:Uri` and `AzureMonitor:ConnectionString` empty, so tests never call Azure |

> The package is `Azure.Monitor.OpenTelemetry.AspNetCore`, and the method is
> `UseAzureMonitor()` on the `AddOpenTelemetry()` builder. There is no
> `Microsoft.Azure.Monitor.OpenTelemetry.AspNetCore` package or `AddAzureMonitor()` method.

## Connection string from Key Vault

```csharp
var keyVaultUri = builder.Configuration["KeyVault:Uri"];

if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    builder.Configuration.AddAzureKeyVault(
        new Uri(keyVaultUri),
        new DefaultAzureCredential());
}
```

- The secret is named `AzureMonitor--ConnectionString`; `--` becomes `:` in .NET
  configuration, so the app reads `AzureMonitor:ConnectionString`.
- `DefaultAzureCredential` uses `az login` on a dev machine and the managed
  identity in Azure. No credential or connection string is stored in the repo.
- The vault uses the RBAC permission model. You need **Key Vault Secrets Officer**
  to write the secret; whatever runs the app needs **Key Vault Secrets User**.

## Exporting to Application Insights

```csharp
var azureMonitorConnectionString =
    builder.Configuration["AzureMonitor:ConnectionString"];

var openTelemetry = builder.Services.AddOpenTelemetry();

if (!string.IsNullOrWhiteSpace(azureMonitorConnectionString))
{
    openTelemetry.UseAzureMonitor(options =>
        options.ConnectionString = azureMonitorConnectionString);
}

openTelemetry
    .ConfigureResource(resource => resource.AddService("QuotesApi"))
    .WithTracing(/* unchanged: custom source, EF Core, OTLP */);
```

`UseAzureMonitor()` throws if there is no connection string, so it is only
turned on when there is one (not in tests, not in a local run without a vault).

### Serilog logs need `writeToProviders: true`

`AddSerilog()` replaces the Microsoft.Extensions.Logging pipeline, so
OpenTelemetry's log provider (which `UseAzureMonitor()` registers) would never
see a log line and the `traces` table would stay empty.

```csharp
builder.Logging.ClearProviders();
builder.Services.AddSerilog(..., preserveStaticLogger: true, writeToProviders: true);
```

`writeToProviders` hands every Serilog event, with its properties, to the
registered providers. `ClearProviders()` removes ASP.NET's default console
provider first; without it every line was printed twice. The OpenTelemetry
provider is registered after it, so it is kept.

`OpenTelemetryLogExportTests` checks this: it plugs an exporter into the
OpenTelemetry log pipeline and asserts the endpoint's log line arrives with
`UserId`, `TraceId` and `Author` as attributes. With `writeToProviders: false`
both tests fail with an empty collection.

### UserId on every log line

`UserIdLogContextMiddleware` runs right after `UseAuthentication()`. It reads the
user's id (Entra `oid`, or `sub` for QuotesApi's own tokens) and pushes it as
the `UserId` log property, which Application Insights stores in
`customDimensions`. It also tags the request span with `enduser.id`.

The request summary line ("HTTP POST /api/quotes responded 403") is written
after that middleware's scope has closed, so `UseSerilogRequestLogging` adds
`UserId` itself through `EnrichDiagnosticContext`. For a 401 or 403 it is the
only line the request writes.

## Create the Azure resources

Needs an Azure subscription. Signed in with `az login`, from Git Bash:

```bash
./infra/provision.sh you@example.com centralindia
```

It creates a resource group with a Log Analytics workspace, a workspace-based
Application Insights resource, a Key Vault holding the connection string, an
email action group and the alert below. It prints the vault URI: put it in
`QuotesApi/appsettings.json` under `KeyVault:Uri`.

Cost for a learning setup is close to zero: the first 5 GB of ingestion a month
is free, Key Vault charges per 10,000 operations, and a log search alert
evaluated every 5 minutes is about $1.50 a month. Delete it all with
`az group delete --name rg-quotes-<suffix> --yes`.

## Querying with KQL

In the Application Insights blade, open **Logs**:

```kql
// One user's log lines, in order
traces
| where timestamp > ago(15m)
| where customDimensions.UserId == "abc"
| order by timestamp asc
```

```kql
// Average POST /api/quotes duration per 5 minutes (what the alert watches)
requests
| where name == "POST /api/quotes"
| summarize avg(duration), count() by bin(timestamp, 5m)
```

```kql
// Everything for one request: its logs, its spans and its SQL
union traces, requests, dependencies
| where operation_Id == "<TraceId from a log line>"
| order by timestamp asc
```

`operation_Id` is the same W3C trace id Serilog writes as `TraceId` and
`ExceptionMiddleware` returns as `traceId`, so a support ticket with a trace id
leads straight to the request.

## The alert

| Setting | Value |
| --- | --- |
| Type | Log search alert on the Application Insights resource |
| Query | `requests \| where name == "POST /api/quotes"` |
| Measure | Average of `duration` |
| Window / frequency | 5 minutes / 5 minutes |
| Condition | greater than 500 (ms) |
| Action | Action group `ag-quotes-oncall` → email |
| Severity | 2 |

A log search alert is used because the built-in "Server response time" metric
can't be filtered to one route. The rule auto-resolves when the average falls back.

Alert only on what someone must act on; everything else belongs on a dashboard.

**To test it**: add `await Task.Delay(700);` to the POST handler, send a few
requests a minute for 10 minutes, wait for the email, then remove the delay.

## Run it locally with the Aspire dashboard

No Azure needed. The .NET Aspire dashboard receives traces, metrics and logs
over OTLP on port 4317, where the app sends them by default.

```bash
docker run -d --name aspire-dashboard \
  -p 18888:18888 -p 4317:18889 \
  -e DASHBOARD__FRONTEND__AUTHMODE=Unsecured \
  -e DASHBOARD__OTLP__AUTHMODE=Unsecured \
  mcr.microsoft.com/dotnet/aspire-dashboard:latest

cd QuotesApi
dotnet run
```

Open http://localhost:18888 and call some endpoints from Swagger. `Unsecured`
is fine on your own machine only; never expose the dashboard that way.

| App Insights (KQL) | Aspire dashboard |
| --- | --- |
| `traces \| where customDimensions.UserId == "abc"` | **Structured logs** → filter `UserId` equals `abc` |
| `union traces, requests, dependencies \| where operation_Id == "..."` | **Traces** → open a trace; **View logs** shows its log lines |
| `requests \| where name == "POST /api/quotes" \| summarize avg(duration)` | **Metrics** → `Microsoft.AspNetCore.Hosting` → `http.server.request.duration`, filter `http.route = /api/quotes`, `http.request.method = POST` |
| Alert → email | Nothing local: watch the metric chart |

Metrics are exported every 60 seconds, so the chart lags by up to a minute.
Data lives in the dashboard's memory and is gone when the container stops.

Stop it with `docker rm -f aspire-dashboard`.

With `KeyVault:Uri` set (and `az login`), the same run also sends everything
to Application Insights; it appears there after 2–5 minutes.

## Tests

```bash
dotnet test AzureAppInsights.slnx
```

- `UserIdLogContextMiddlewareTests` (unit): Entra and custom-JWT user ids,
  anonymous requests, the span tag, and the property being removed after the request.
- `OpenTelemetryLogExportTests` (integration): Serilog events reach the
  OpenTelemetry log pipeline with `UserId`, `TraceId` and structured properties,
  including the request summary line of a request refused with 403.
- All test hosts set `KeyVault:Uri` and `AzureMonitor:ConnectionString` to
  empty, so the suite never calls Azure, even on a machine with a vault configured.

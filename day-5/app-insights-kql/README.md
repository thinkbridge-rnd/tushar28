# Day 5 — Verify in App Insights with your first KQL

**Exercise:** paste a screenshot of the KQL result and one observation: which
endpoint surprised you (slowest, lowest count, etc.)?

| Deliverable | Where |
| --- | --- |
| Screenshot of the KQL result | [1. KQL result](#1-kql-result) |
| One observation | [2. Observation](#2-observation-post-apicollections-was-the-surprise) |

QuotesApi was deployed with [azd](../azd-deploy/README.md), and its telemetry goes to
the Application Insights resource `appi-yxumfy6hwna2y`.
[`scripts/generate-traffic.ps1`](scripts/generate-traffic.ps1) sent traffic to the
live app, and this KQL query summarizes those 126 requests per endpoint.

## The query

[`kql/endpoint-latency.kql`](kql/endpoint-latency.kql). Run it in the Application
Insights resource → **Logs**:

```kql
requests
| where timestamp > ago(30m)
| summarize count(), p50=percentile(duration, 50), p99=percentile(duration, 99) by name
| order by p99 desc
```

For the screenshot, the `ago(30m)` filter was replaced with the fixed window of
that traffic run, `between (datetime(2026-12-12T04:26:30Z) .. datetime(2026-12-12T04:56:30Z))`,
so the result doesn't change when the query is run again later.

## 1. KQL result

![KQL result in Application Insights Logs for appi-yxumfy6hwna2y](docs/kql-result-azure.png)

The same rows as text (ms, 1 decimal place):

<!-- kql-result:start -->
| name | count_ | p50 (ms) | p99 (ms) |
|---|---:|---:|---:|
| `GET /api/quotes/{id:int}` | 20 | 2.0 | 592.3 |
| `POST /api/collections/` | 20 | 76.3 | 429.6 |
| `GET /api/collections/{id:int}` | 20 | 2.8 | 295.8 |
| `GET /health` | 22 | 0.5 | 209.4 |
| `POST /api/auth/login` | 4 | 57.4 | 62.9 |
| `GET /api/quotes` | 20 | 0.9 | 51.1 |
| `GET /api/collections/` | 20 | 2.2 | 39.9 |
<!-- kql-result:end -->

## 2. Observation: `POST /api/collections/` was the surprise

**`POST /api/collections/` had by far the highest p50: 76 ms, against 1–3 ms for
every GET.** All it does is insert one row into SQLite, and the `dependencies`
table shows that insert took only 0.2 ms.

The extra time came from the client. PowerShell's `Invoke-WebRequest` sends
`Expect: 100-continue` with every POST body. The server starts timing, replies
`100 Continue`, and then waits for the body, so the server-side duration includes
one network round trip to my machine. I checked with curl: the same POST took
2.5–8.5 ms without that header and 51–58 ms with it. `POST /api/auth/login`
(57 ms p50) showed the same effect.

**Takeaway:** a server-side `duration` is not the same as server work. Before
treating an endpoint as slow, compare `requests.duration` with the
`dependencies` it made.

Two smaller points from the same table:

- **Slowest p99:** `GET /api/quotes/{id:int}` at 592 ms, but its p50 is 2 ms.
  With 20 calls, p99 is the single slowest call, which is the cold first database
  query (EF Core builds its model and opens the first connection). Every route
  shows this pattern: a p50 of a few ms and a much higher p99.
- **Lowest count:** `POST /api/auth/login`, with 4 calls, because the traffic
  script calls it only every 5th round.

## Saved as a function

`azd up` creates the function from
[`azd-deploy/infra/resources.bicep`](../azd-deploy/infra/resources.bicep) (resource
`endpointLatencyFunction`), so it exists as soon as the infrastructure does:

- Alias: `EndpointLatency`, in category `QuotesApi`.
- Parameter: `lookback:timespan = 30m`.
- Query: [`kql/endpoint-latency.workspace.kql`](kql/endpoint-latency.workspace.kql).
- It is saved in the Log Analytics workspace, so it uses the workspace table
  names: `AppRequests`, `TimeGenerated` and `DurationMs`.

Run it from the workspace's **Logs** tab:

```kql
EndpointLatency()       // last 30 minutes
EndpointLatency(2h)     // last 2 hours
```

## App Insights wiring (azd)

[`azd-deploy/infra/resources.bicep`](../azd-deploy/infra/resources.bicep) adds:

- **`appi-<token>`**, a workspace-based Application Insights resource on the
  existing Log Analytics workspace.
- **Its connection string**, stored as the container app secret
  `appinsights-connection-string` and passed to the app as two variables:
  - `AzureMonitor__ConnectionString`: `Program.cs` calls `UseAzureMonitor()`
    only when `AzureMonitor:ConnectionString` is set, so the app reads this one.
  - `APPLICATIONINSIGHTS_CONNECTION_STRING`: the standard name.
- **Outputs**, which `run-kql.ps1` reads through `azd env get-value`:
  - `APPLICATIONINSIGHTS_NAME`
  - `AZURE_RESOURCE_GROUP`
  - `AZURE_LOG_ANALYTICS_WORKSPACE_NAME`

## How to reproduce

From `day-5/azd-deploy` (JWT key setup is in its [README](../azd-deploy/README.md)):

```powershell
azd up
```

Then from `day-5/app-insights-kql/scripts`:

```powershell
$url = azd env get-value SERVICE_API_URI --cwd ..\..\azd-deploy
powershell -ExecutionPolicy Bypass -File .\generate-traffic.ps1 -BaseUrl $url

# Wait 2-3 minutes for ingestion, then run the query and write the table above:
powershell -ExecutionPolicy Bypass -File .\run-kql.ps1
```

`run-kql.ps1` replaces the table between the `kql-result` markers in this README.

Before Azure was available, the same query was tested locally in Azure Data
Explorer with [`kql/local-test.kql`](kql/local-test.kql).

# Day 5 — Verify in App Insights with your first KQL

## The query

[`kql/endpoint-latency.kql`](kql/endpoint-latency.kql). Run it in the Application Insights resource → **Logs**:

```kql
requests
| where timestamp > ago(30m)
| summarize count(), p50=percentile(duration, 50), p99=percentile(duration, 99) by name
| order by p99 desc
```

## KQL result screenshot

### Azure App Insights

<!-- kql-result:start -->
> **Pending:** not run yet (no Azure subscription). `scripts/run-kql.ps1` replaces this block with the real result, and the portal screenshot goes in `docs/kql-result-azure.png`.
<!-- kql-result:end -->

### Local run (until Azure is available)

The same query, unchanged, over 126 real QuotesApi requests. The API ran locally
in Production mode with the same settings as the Azure container, and
`scripts/generate-traffic.ps1` sent the requests. `duration` is the server-side time from
Serilog's request log, the same span App Insights stores. Data and query:
[`kql/local-test.kql`](kql/local-test.kql), run in
[Azure Data Explorer](https://dataexplorer.azure.com) (free, no subscription).

![KQL result in Azure Data Explorer](docs/kql-result-local.png)

The same result as a chart. Every p99 bar towers over its p50:

![KQL result as a chart](docs/kql-result-local-chart.png)

| name | count_ | p50 (ms) | p99 (ms) |
|---|---:|---:|---:|
| `GET /api/quotes/{id:int}` | 20 | 1.8 | 534.6 |
| `POST /api/collections/` | 20 | 4.3 | 379.7 |
| `GET /api/collections/{id:int}` | 20 | 3.0 | 228.7 |
| `GET /health` | 22 | 0.3 | 222.8 |
| `POST /api/auth/login` | 4 | 2.5 | 170.1 |
| `GET /api/collections/` | 20 | 2.2 | 41.9 |
| `GET /api/quotes` | 20 | 0.5 | 33.7 |

## Observation

**The slowest endpoint was `GET /api/quotes/{id:int}`, which returned only 404s.**
Its p99 was 535 ms, but its p50 was 1.8 ms. It was the first endpoint in the run
to query the database, so its first call paid the one-off startup cost: EF Core
builds its model and opens the first SQLite connection. Every endpoint follows
this pattern: a p50 of a few milliseconds and a p99 of 30–535 ms. With only 20
calls per endpoint, p99 is just the slowest call, which is the cold first one. So
this p99 measures startup, not steady-state speed. In Azure this matters more,
because the app scales to zero and every scale-up starts cold again.

**Lowest count:** `POST /api/auth/login`, with 4 calls, because the traffic
script calls it only every 5th round. Its 2.5 ms p50 shows something else: for
an unknown email, `AuthService.LoginAsync` returns before `BCrypt.Verify` runs,
so a wrong email answers much faster than a wrong password. That timing
difference shows whether an account exists. I noted it for a later fix.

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

To save it from the portal as well: App Insights → **Logs** → paste the query →
**Save** → **Save as function** → name it `EndpointLatency`.

## App Insights wiring (azd)

[`azd-deploy/infra/resources.bicep`](../azd-deploy/infra/resources.bicep) now adds:

- **`appi-<token>`**, a workspace-based Application Insights resource on the
  existing Log Analytics workspace.
- **Its connection string**, stored as the container app secret
  `appinsights-connection-string` and passed to the app as two variables:
  - `AzureMonitor__ConnectionString`: `Program.cs` calls `UseAzureMonitor()`
    only when `AzureMonitor:ConnectionString` is set, so the app reads this one.
  - `APPLICATIONINSIGHTS_CONNECTION_STRING`: the standard name.
- **New outputs**, which `run-kql.ps1` reads through `azd env get-value`:
  - `APPLICATIONINSIGHTS_NAME`
  - `AZURE_RESOURCE_GROUP`
  - `AZURE_LOG_ANALYTICS_WORKSPACE_NAME`

## Steps once a subscription is available

From `day-5/azd-deploy` (JWT key setup is in its [README](../azd-deploy/README.md)):

```powershell
azd up
```

Then from `day-5/app-insights-kql/scripts`:

```powershell
$url = azd env get-value SERVICE_API_URI --cwd ..\..\azd-deploy
powershell -ExecutionPolicy Bypass -File .\generate-traffic.ps1 -BaseUrl $url

# Wait 2-3 minutes for ingestion, then:
powershell -ExecutionPolicy Bypass -File .\run-kql.ps1
```

Finally, in the portal, open App Insights → **Logs**, run the query, and save a
screenshot as `docs/kql-result-azure.png`. Add it under *Azure App Insights* above
and update the observation if the Azure numbers differ.

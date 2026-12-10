# Day 4 — Azure Application Insights

QuotesApi sends logs, metrics and traces to Azure Application Insights through
OpenTelemetry. The connection string comes from Key Vault and is never hardcoded.

## App Insights connection setup

**Packages** (`QuotesApi/QuotesApi.csproj`)

```xml
<PackageReference Include="Azure.Monitor.OpenTelemetry.AspNetCore" Version="1.6.0" />
<PackageReference Include="Azure.Extensions.AspNetCore.Configuration.Secrets" Version="1.5.2" />
<PackageReference Include="Azure.Identity" Version="1.21.0" />
```

The package is `Azure.Monitor.OpenTelemetry.AspNetCore`, and the method is
`UseAzureMonitor()`.

**Connection string from Key Vault** (`QuotesApi/Program.cs`)

```csharp
var keyVaultUri = builder.Configuration["KeyVault:Uri"];

if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    builder.Configuration.AddAzureKeyVault(
        new Uri(keyVaultUri),
        new DefaultAzureCredential());
}
```

- The Key Vault secret is named `AzureMonitor--ConnectionString`. .NET reads it
  as `AzureMonitor:ConnectionString`.
- `appsettings.json` holds only the vault URI, which is not a secret:
  `"KeyVault": { "Uri": "https://<vault-name>.vault.azure.net/" }`.
- `DefaultAzureCredential` signs in with `az login` locally and with the managed
  identity in Azure. That identity needs the **Key Vault Secrets User** role.

**Export to Application Insights** (`QuotesApi/Program.cs`)

```csharp
var azureMonitorConnectionString =
    builder.Configuration["AzureMonitor:ConnectionString"];

var openTelemetry = builder.Services.AddOpenTelemetry();

if (!string.IsNullOrWhiteSpace(azureMonitorConnectionString))
{
    openTelemetry.UseAzureMonitor(options =>
        options.ConnectionString = azureMonitorConnectionString);
}
```

`UseAzureMonitor()` exports traces, metrics and logs. It throws when there is no
connection string, so it is turned on only when one exists.

**Serilog logs to App Insights** (`QuotesApi/Program.cs`)

```csharp
builder.Logging.ClearProviders();
builder.Services.AddSerilog(
    (services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(services.GetRequiredService<IConfiguration>())
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
    preserveStaticLogger: true,
    writeToProviders: true);
```

`AddSerilog()` replaces .NET's logging pipeline, which Azure Monitor reads logs
from. `writeToProviders: true` passes every Serilog event back to that pipeline;
without it, no logs reach App Insights. `UserIdLogContextMiddleware` adds a
`UserId` property to every log line, which App Insights stores in `customDimensions`.

## KQL queries

Run these in the Application Insights resource → **Logs**.

**Slowest 10 requests in the last hour**

```kql
requests
| where timestamp > ago(1h)
| top 10 by duration desc
| project timestamp, name, duration, resultCode, success, operation_Id
```

`duration` is in milliseconds. `operation_Id` is the request's trace id: use it
to find everything that request did.

```kql
union traces, dependencies
| where operation_Id == "<operation_Id from above>"
| order by timestamp asc
```

**One user's logs in the last 15 minutes**

```kql
traces
| where timestamp > ago(15m)
| where customDimensions.UserId == "abc"
| order by timestamp asc
```

## Alert

Average response time of `POST /api/quotes` above 500 ms over 5 minutes → email.

| Setting | Value |
| --- | --- |
| Type | Log search alert on the Application Insights resource |
| Query | `requests \| where name == "POST /api/quotes"` |
| Measure | Average of `duration` |
| Window / frequency | 5 minutes / 5 minutes |
| Condition | Greater than 500 |
| Action | Action group with an email notification |

`infra/provision.sh` creates the App Insights resource, the Key Vault secret and
this alert: `./infra/provision.sh <alert-email> [location]`.

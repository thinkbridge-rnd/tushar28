# Day 5 — Deploy QuotesApi with azd

## azure.yaml

`day-5/azd-deploy/azure.yaml`

```yaml
name: quotes-api
services:
  api:
    # The same QuotesApi project the container-image exercise built.
    # No Dockerfile: azd builds the image with `dotnet publish` (SDK container support).
    project: ../container-image/QuotesApi
    language: dotnet
    host: containerapp
```

The infrastructure is in [infra/main.bicep](infra/main.bicep) and [infra/resources.bicep](infra/resources.bicep):

- Log Analytics workspace
- Application Insights, stored in that workspace, plus the saved KQL function `EndpointLatency` (see [app-insights-kql](../app-insights-kql/README.md))
- Azure Container Registry (Basic)
- managed identity with AcrPull, so the app pulls images without a password
- Container Apps environment
- Container app with:
  - external ingress on port 8080
  - HTTP scale rule, 0–3 replicas
  - `Jwt__SigningKey` stored as a secret
  - SQLite in `/tmp`
  - OTLP export off
  - App Insights connection string stored as a secret and passed as `AzureMonitor__ConnectionString`

## azd up output

```
Not run yet: needs an Azure subscription.
```

## Live URL

```
Not deployed yet.
```

## curl to /health

```
Not deployed yet.
```

## How to run it

Install azd on Windows with `winget install Microsoft.Azd`, or on macOS with `brew install azd`. Then, from `day-5/azd-deploy`:

```powershell
azd auth login
azd env new quotes-dev --location centralindia

# JWT signing key: 32 random bytes, Base64. Stored only in .azure/ (git-ignored).
$bytes = New-Object byte[] 32
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
azd env set JWT_SIGNING_KEY ([Convert]::ToBase64String($bytes))

azd up
```

`azd up` asks which subscription to use. It then:

1. provisions the Bicep
2. builds QuotesApi with `dotnet publish`
3. pushes the image to the registry
4. deploys the image to the container app
5. prints the URL

Paste its output above. Then check health:

```powershell
curl.exe -i https://<app>.<hash>.centralindia.azurecontainerapps.io/health
```

The first request can take a few seconds, because the app scales to zero when idle.

To delete everything afterwards:

```powershell
azd down --purge --force
```

# Day 5 — Deploy via azd CLI

**Exercise:** paste your azure.yaml, the `azd up` output, the live URL, and a
curl to /health returning 200.

| Deliverable | Where |
| --- | --- |
| azure.yaml | [1. azure.yaml](#1-azureyaml) |
| `azd up` output | [2. azd up output](#2-azd-up-output) |
| Live URL | [3. Live URL](#3-live-url) |
| curl to /health returning 200 | [4. curl to /health](#4-curl-to-health) |

QuotesApi is deployed to Azure Container Apps with one command, `azd up`.
azd provisions the Bicep in [infra/](infra/), builds the image with
`dotnet publish` (no Dockerfile, the same image as
[container-image](../container-image/README.md)), pushes it to the registry,
and deploys it.

## Result at a glance

| Check | Result |
| --- | --- |
| `azd up` | `SUCCESS` in 2 min 29 s (provisioning 1 min 31 s, deploying 57 s) |
| Live URL | https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/ |
| `GET /health` | `HTTP/1.1 200 OK`, body `Healthy` |

## 1. azure.yaml

`day-5/azd-deploy/azure.yaml`

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/Azure/azure-dev/main/schemas/v1.0/azure.yaml.json

name: quotes-api
services:
  api:
    # The same QuotesApi project the container-image exercise built.
    # No Dockerfile: azd builds the image with `dotnet publish` (SDK container support).
    project: ../container-image/QuotesApi
    language: dotnet
    host: containerapp
```

| Field | Value | Meaning |
| --- | --- | --- |
| `name` | `quotes-api` | The azd project name. |
| `services.api.project` | `../container-image/QuotesApi` | The same QuotesApi project the container-image exercise built. |
| `language` | `dotnet` | azd builds it with `dotnet publish`, using the csproj container properties. |
| `host` | `containerapp` | azd deploys the image to an Azure Container App. |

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
  - trace sampling at 100% (`OTEL_TRACES_SAMPLER=microsoft.fixed_percentage`)

## 2. `azd up` output

The `azd up` that produced the working deployment:

```
PS> azd up
Initialize bicep provider

Provisioning and deploying (azd up)
Packaging overlaps with provisioning for faster execution.

  api: Packaging
Initialize bicep provider
Creating a deployment plan
Comparing deployment state
Validating deployment
Creating/Updating resources
  You can view detailed progress in the Azure Portal:
  https://portal.azure.com/#view/HubsExtension/DeploymentDetailsBlade/~/overview/id/%2Fsubscriptions%2F<subscription-id>%2Fproviders%2FMicrosoft.Resources%2Fdeployments%2Fquotes-dev-1797048983

  (✓) Done: Resource group: rg-quotes-dev (2.233s)
  (✓) Done: Container Registry: cryxumfy6hwna2y (276ms)
  (✓) Done: Log Analytics workspace: log-yxumfy6hwna2y (21.686s)
  (✓) Done: Application Insights: appi-yxumfy6hwna2y (1.898s)
  (✓) Done: Container Apps Environment: cae-yxumfy6hwna2y (2.38s)
  api: Publishing
  api: Publishing (Logging into registry)
  api: Publishing (Publishing container image)
  api: Deploying [40s]
  api: Deploying (Updating container app revision) [40s]
  api: Deploying (Waiting for container revision (15s)) [55s]
  api: Deploying (Fetching endpoints for service) [57s]
  api: Done [57s]
  - Endpoint: https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/ 

SUCCESS: Your application was provisioned and deployed to Azure in 2 minutes 29 seconds.
  Provisioning: 1 minute 31 seconds
  Deploying:    57 seconds
```

<details>
<summary>The first <code>azd up</code>, which created every resource (the app did not start: see below)</summary>

```
PS> azd up
Initialize bicep provider

Provisioning and deploying (azd up)
Packaging overlaps with provisioning for faster execution.

  api: Packaging
Initialize bicep provider
Creating a deployment plan
Comparing deployment state
Validating deployment
Creating/Updating resources
  You can view detailed progress in the Azure Portal:
  https://portal.azure.com/#view/HubsExtension/DeploymentDetailsBlade/~/overview/id/%2Fsubscriptions%2F<subscription-id>%2Fproviders%2FMicrosoft.Resources%2Fdeployments%2Fquotes-dev-1797047678

  (✓) Done: Resource group: rg-quotes-dev (2.525s)
  (✓) Done: Log Analytics workspace: log-yxumfy6hwna2y (23.881s)
  (✓) Done: Container Registry: cryxumfy6hwna2y (1m25.124s)
  (✓) Done: Application Insights: appi-yxumfy6hwna2y (3.431s)
  (✓) Done: Container Apps Environment: cae-yxumfy6hwna2y (2m12.306s)
  (✓) Done: Container App: ca-api-yxumfy6hwna2y (33.58s)
  api: Publishing
  api: Publishing (Logging into registry) [1s]
  api: Publishing (Publishing container image) [3s]
  api: Deploying [1m29s]
  api: Deploying (Updating container app revision) [1m29s]
  api: Deploying (Waiting for container revision (15s)) [1m44s]
  api: Deploying (Fetching endpoints for service) [1m48s]
  api: Done [1m48s]
  - Endpoint: https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/ 

SUCCESS: Your application was provisioned and deployed to Azure in 5 minutes 56 seconds.
  Provisioning: 4 minutes 7 seconds
  Deploying:    1 minute 48 seconds
```

</details>

## 3. Live URL

https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/

This is the `Endpoint` that `azd up` printed above. The app scales to zero when
idle, so the first request after a quiet period can take a few seconds.

## 4. curl to /health

```
$ curl -i https://ca-api-yxumfy6hwna2y.blacksky-cdecbd2d.centralindia.azurecontainerapps.io/health
HTTP/1.1 200 OK
content-type: text/plain
date: Sat, 12 Dec 2026 04:18:49 GMT
server: Kestrel
cache-control: no-store, no-cache
expires: Thu, 01 Jan 1970 00:00:00 GMT
pragma: no-cache
transfer-encoding: chunked

Healthy
```

`200 OK` with body `Healthy` comes from `app.MapHealthChecks("/health")` in
QuotesApi, running in the container app.

## What I had to fix

The first `azd up` printed SUCCESS, but the container app kept serving the
placeholder image, and `/health` returned 404. Two problems caused that:

1. **`ImagePullFailure`.** The csproj set the older `ContainerImageName=quotes-api`
   property, which took priority over the `-p:ContainerRepository=quotes-api/api-quotes-dev`
   that azd passes. The image was pushed as `quotes-api:<tag>`, so the container
   app pulled a name that didn't exist. Fix: the csproj now sets
   `ContainerRepository`, which azd can override.
2. **Exit code 139 (segfault).** azd publishes with `-r linux-x64` (glibc), but the
   base image was Alpine (musl), so native SQLite crashed on startup. Fix: when
   `RuntimeIdentifier` is `linux-x64`, the csproj uses the Debian-based
   `mcr.microsoft.com/dotnet/aspnet:10.0`. A local build without `-r` still uses Alpine.

Running `azd up` a second time then hit a Bicep bug. Once the app existed, it
failed with *Circular dependency detected on resource ca-api-…*, because
`resources.bicep` referenced the app as `existing` in the same template that
deploys it. Reading the current image now happens in a separate module,
[infra/fetch-container-image.bicep](infra/fetch-container-image.bicep), so
re-provisioning works and keeps the deployed image.

The last fix was for telemetry. App Insights received only 34 of 124 requests from
`generate-traffic.ps1`, because the Azure Monitor distro rate-limits to 5 traces/s
by default and dropped the rest. The container app now sets
`OTEL_TRACES_SAMPLER=microsoft.fixed_percentage` and `OTEL_TRACES_SAMPLER_ARG=1.0`,
which keeps 100% of requests. After that, 124 of 124 arrived.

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

Then check health:

```powershell
curl.exe -i https://<app>.<hash>.centralindia.azurecontainerapps.io/health
```

The first request can take a few seconds, because the app scales to zero when idle.

To delete everything afterwards:

```powershell
azd down --purge --force
```

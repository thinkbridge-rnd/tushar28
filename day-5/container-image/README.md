# Day 5 — Container image from dotnet publish (no Dockerfile)

**Exercise:** paste your csproj container properties, the docker run output,
and a curl to a health endpoint.

| Deliverable | Where |
| --- | --- |
| csproj container properties | [1. csproj container properties](#1-csproj-container-properties) |
| docker run output | [2. docker run output](#2-docker-run-output) |
| curl to a health endpoint | [3. curl to the health endpoint](#3-curl-to-the-health-endpoint) |

QuotesApi has no Dockerfile. The .NET SDK builds the image itself from
properties in the csproj, using `dotnet publish /t:PublishContainer`.

## Result at a glance

| Check | Result |
| --- | --- |
| Image | `quotes-api:0.1.0`, on `mcr.microsoft.com/dotnet/aspnet:10.0-alpine` |
| Container start | Listening on `http://[::]:8080`, environment `Production` |
| `GET /health` | `HTTP/1.1 200 OK`, body `Healthy` |

## 1. csproj container properties

`QuotesApi/QuotesApi.csproj`

```xml
<!-- Container image built by `dotnet publish /t:PublishContainer` (no Dockerfile). -->
<PropertyGroup>
  <ContainerRepository>quotes-api</ContainerRepository>
  <ContainerImageTag>0.1.0</ContainerImageTag>
  <ContainerBaseImage>mcr.microsoft.com/dotnet/aspnet:10.0-alpine</ContainerBaseImage>
</PropertyGroup>

<!-- azd publishes with `-r linux-x64` (glibc). Native SQLite built for glibc segfaults
     on Alpine (musl), so that build uses the Debian-based image instead. -->
<PropertyGroup Condition="'$(RuntimeIdentifier)' == 'linux-x64'">
  <ContainerBaseImage>mcr.microsoft.com/dotnet/aspnet:10.0</ContainerBaseImage>
</PropertyGroup>
```

| Property | Value | Why |
| --- | --- | --- |
| `ContainerRepository` | `quotes-api` | The image name. Used instead of the older `ContainerImageName` so that azd can override it with `-p:ContainerRepository=...`. See [azd-deploy](../azd-deploy/README.md#what-i-had-to-fix). |
| `ContainerImageTag` | `0.1.0` | A fixed version tag, not `latest`. |
| `ContainerBaseImage` | `aspnet:10.0-alpine` | A small runtime-only base image. |
| `ContainerBaseImage` (when `linux-x64`) | `aspnet:10.0` | The Debian-based image, because native SQLite built for glibc crashes on Alpine. |

Build the image (needs Docker running):

```bash
cd QuotesApi
dotnet publish /t:PublishContainer
```

## 2. docker run output

```
$ docker run -p 8080:8080 \
    -e Jwt__SigningKey="<base64-key>" \
    -e ConnectionStrings__DefaultConnection="Data Source=/tmp/quotes.db" \
    -e Telemetry__ExportToOtlp=false \
    quotes-api:0.1.0

[03:42:49 WRN] [] Microsoft.AspNetCore.DataProtection.Repositories.FileSystemXmlRepository: Storing keys in a directory '/home/app/.aspnet/DataProtection-Keys' that may not be persisted outside of the container. Protected data will be unavailable when container is destroyed. For more information go to https://aka.ms/aspnet/dataprotectionwarning
[03:42:49 WRN] [] Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager: No XML encryptor configured. Key {a6684151-4f44-4f61-b5ec-479c3cfa7110} may be persisted to storage in unencrypted form.
[03:42:49 INF] [] Microsoft.Hosting.Lifetime: Now listening on: http://[::]:8080
[03:42:49 INF] [] Microsoft.Hosting.Lifetime: Application started. Press Ctrl+C to shut down.
[03:42:49 INF] [] Microsoft.Hosting.Lifetime: Hosting environment: Production
[03:42:49 INF] [] Microsoft.Hosting.Lifetime: Content root path: /app
[03:42:50 INF] [be7aea6a583dec4dcd65adac63976337] Serilog.AspNetCore.RequestLoggingMiddleware: HTTP GET /health responded 200 in 63.1761 ms
```

What the environment variables do:

- `Jwt__SigningKey` supplies the JWT signing key. Outside Development it comes
  from the environment, not user secrets.
- `ConnectionStrings__DefaultConnection` puts the SQLite file in `/tmp`, which
  the container's non-root `app` user can write to.
- `Telemetry__ExportToOtlp=false` turns off trace export, because no collector
  is running.

The two `WRN` lines are expected. The Data Protection keys stay inside the
container and are lost when it is removed. The last line is the curl below,
logged by the server.

## 3. curl to the health endpoint

`/health` is mapped in `Program.cs` with `app.MapHealthChecks("/health")`.

```
$ curl -i http://localhost:8080/health

HTTP/1.1 200 OK
Content-Type: text/plain
Date: Fri, 11 Dec 2026 03:42:50 GMT
Server: Kestrel
Cache-Control: no-store, no-cache
Expires: Thu, 01 Jan 1970 00:00:00 GMT
Pragma: no-cache
Transfer-Encoding: chunked

Healthy
```

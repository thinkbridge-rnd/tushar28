# Day 5 — Container image from dotnet publish (no Dockerfile)

## csproj container properties

`QuotesApi/QuotesApi.csproj`

```xml
<PropertyGroup>
  <ContainerImageName>quotes-api</ContainerImageName>
  <ContainerImageTag>0.1.0</ContainerImageTag>
  <ContainerBaseImage>mcr.microsoft.com/dotnet/aspnet:10.0-alpine</ContainerBaseImage>
</PropertyGroup>
```

## docker run output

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

## curl to the health endpoint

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

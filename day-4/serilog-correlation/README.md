# Day 4 — Serilog with Correlation IDs

## Serilog Setup

**Program.cs**

```csharp
builder.Services.AddSerilog(
    (services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(services.GetRequiredService<IConfiguration>())
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
    preserveStaticLogger: true);

var app = builder.Build();

app.UseTraceIdLogContext();

app.UseSerilogRequestLogging(options =>
    options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

app.UseMiddleware<ExceptionMiddleware>();
```

**Middleware/TraceIdLogContextMiddleware.cs**

```csharp
public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
{
    if (Activity.Current is { } activity)
    {
        context.TraceIdentifier = activity.TraceId.ToHexString();
    }

    using (LogContext.PushProperty("TraceId", context.TraceIdentifier))
    {
        await next(context);
    }
}
```

**appsettings.json**

```json
"Serilog": {
    "Using": [ "Serilog.Sinks.Console" ],
    "MinimumLevel": {
        "Default": "Information",
        "Override": {
            "Microsoft.AspNetCore": "Warning",
            "Microsoft.EntityFrameworkCore": "Warning",
            "System.Net.Http.HttpClient": "Warning"
        }
    },
    "WriteTo": [
        {
            "Name": "Console",
            "Args": {
                "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] [{TraceId}] {SourceContext}: {Message:lj}{NewLine}{Exception}"
            }
        }
    ]
}
```

**appsettings.Development.json**

```json
"Serilog": {
    "MinimumLevel": {
        "Override": {
            "Microsoft.EntityFrameworkCore.Database.Command": "Debug"
        }
    }
}
```

## Structured Log Output — Single Request

`GET /api/quotes/99999` in Development. Every line carries the same TraceId, `92dd46d1d4d8ac951a64654e951f4e03`:

```text
[09:57:24 DBG] [92dd46d1d4d8ac951a64654e951f4e03] Microsoft.EntityFrameworkCore.Database.Command: Initialized DbCommand for 'ExecuteReader' (0ms).
[09:57:24 DBG] [92dd46d1d4d8ac951a64654e951f4e03] Microsoft.EntityFrameworkCore.Database.Command: Executing DbCommand [Parameters=[@id='?' (DbType = Int32)], CommandType='Text', CommandTimeout='30']
[09:57:24 INF] [92dd46d1d4d8ac951a64654e951f4e03] Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (1ms) [Parameters=[@id='?' (DbType = Int32)], CommandType='Text', CommandTimeout='30']
[09:57:24 WRN] [92dd46d1d4d8ac951a64654e951f4e03] Program: Quote 99999 was not found
[09:57:24 INF] [92dd46d1d4d8ac951a64654e951f4e03] Serilog.AspNetCore.RequestLoggingMiddleware: HTTP GET /api/quotes/99999 responded 404 in 124.2683 ms
```

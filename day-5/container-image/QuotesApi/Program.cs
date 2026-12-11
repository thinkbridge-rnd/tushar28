
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Services;
using QuotesApi.Services.Auth;
using Microsoft.OpenApi;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Authorization.Handlers;
using QuotesApi.Authorization.Requirements;
using QuotesApi.Repositories;
using QuotesApi.Models;
using QuotesApi.Options;
using Microsoft.Extensions.Options;
using Serilog;
using OpenTelemetry.Resources;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using QuotesApi.Telemetry;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;

// Startup-only logger: records a crash before the host's own logger exists.
// The host builds its own Serilog logger from configuration below.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Secrets: when KeyVault:Uri is set, every secret in the vault becomes a
    // configuration value ("AzureMonitor--ConnectionString" is read as
    // "AzureMonitor:ConnectionString"). DefaultAzureCredential signs in with
    // `az login` locally and with the managed identity in Azure, so no
    // credential is stored anywhere. Empty in tests: they never call Azure.
    var keyVaultUri = builder.Configuration["KeyVault:Uri"];

    if (!string.IsNullOrWhiteSpace(keyVaultUri))
    {
        builder.Configuration.AddAzureKeyVault(
            new Uri(keyVaultUri),
            new DefaultAzureCredential());
    }

    // Logging: Serilog replaces the default logger. Levels, sinks and the
    // output template come from the "Serilog" section of appsettings.json.
    // preserveStaticLogger keeps each host's logger out of the static Log.Logger,
    // so integration tests that start several hosts don't replace each other's.
    // writeToProviders also hands every event to the registered
    // Microsoft.Extensions.Logging providers. OpenTelemetry's log exporter is
    // one of them: without it, no log line would reach Application Insights.
    // ClearProviders first removes ASP.NET's default console and debug
    // providers, which would otherwise print every line a second time.
    // OpenTelemetry's provider is registered later, so it is kept.
    builder.Logging.ClearProviders();
    builder.Services.AddSerilog(
        (services, loggerConfiguration) => loggerConfiguration
            .ReadFrom.Configuration(services.GetRequiredService<IConfiguration>())
            .ReadFrom.Services(services)
            .Enrich.FromLogContext(),
        preserveStaticLogger: true,
        writeToProviders: true);

    // OpenTelemetry: traces, metrics and logs.
    // - Traces: one per request, with child spans for each EF Core query,
    //   each outbound HttpClient call and our own QuotesApi spans.
    // - Metrics: request duration and count per route, HttpClient calls,
    //   and .NET runtime (GC, thread pool, memory).
    // - Logs: every Serilog event (writeToProviders above), with its
    //   properties (TraceId, UserId, ...) as attributes.
    // The OTLP exporters send to http://localhost:4317 unless
    // OTEL_EXPORTER_OTLP_ENDPOINT says otherwise. The .NET Aspire dashboard
    // shows all three signals locally; Jaeger shows only traces.
    // The trace id is the one Serilog already logs, so logs and traces match.
    // Telemetry:ExportToOtlp=false turns OTLP export off (the test hosts do,
    // as no collector runs there and each host would wait for one on shutdown).
    var exportToOtlp = builder.Configuration.GetValue("Telemetry:ExportToOtlp", true);

    // Application Insights: the Azure Monitor distro exports traces, metrics
    // and logs. The connection string comes from Key Vault (see above), never
    // from a file in the repo. Without one, Azure Monitor stays off (tests,
    // or a local run with no vault), since UseAzureMonitor throws without it.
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
        .WithTracing(tracing =>
        {
            tracing
                .AddSource(QuotesApiTelemetry.SourceName)
                .AddAspNetCoreInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                .AddHttpClientInstrumentation();

            if (exportToOtlp)
            {
                tracing.AddOtlpExporter();
            }
        })
        .WithMetrics(metrics =>
        {
            metrics
                // http.server.request.duration, by method, route and status:
                // the local view of what the App Insights alert watches.
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                // Built into .NET 9+: GC, thread pool, memory, exceptions.
                .AddMeter("System.Runtime");

            if (exportToOtlp)
            {
                metrics.AddOtlpExporter();
            }
        });

    if (exportToOtlp)
    {
        openTelemetry.WithLogging(
            logging => logging.AddOtlpExporter(),
            // Sends the rendered message as well as the template, so the
            // dashboard shows "Quote 5 created by Seneca", not just "{QuoteId}".
            options => options.IncludeFormattedMessage = true);
    }

    // Infrastructure
    builder.Services.AddInfrastructure(builder.Configuration);

    // Authentication configuration
    const string CustomJwtScheme = "CustomJwt";
    const string EntraJwtScheme = "EntraJwt";
    const string SmartJwtScheme = "SmartJwt";

    // Typed "Jwt" settings. The validator rejects a missing or weak key, and
    // ValidateOnStart runs it at startup instead of on the first login.
    builder.Services
        .AddOptions<JwtOptions>()
        .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
        .ValidateOnStart();
    builder.Services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

    // The custom JWT handler reads the same JwtOptions from DI, so token
    // issuing (AuthService) and token validation always agree.
    builder.Services
        .AddOptions<JwtBearerOptions>(CustomJwtScheme)
        .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
        {
            var options = jwt.Value;

            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = options.Issuer,

                ValidateAudience = true,
                ValidAudience = options.Audience,

                ValidateLifetime = true,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(options.SigningKeyBytes),

                ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },

                ClockSkew = TimeSpan.Zero
            };
        });

    var entraSettings = builder.Configuration.GetSection("EntraId");

    var tenantId = entraSettings["TenantId"]
        ?? throw new InvalidOperationException("Entra TenantId is missing.");

    var entraClientId = entraSettings["ClientId"]
        ?? throw new InvalidOperationException("Entra ClientId is missing.");

    var entraAudience = entraSettings["Audience"]
        ?? throw new InvalidOperationException("Entra Audience is missing.");

    var entraIssuer =
        $"https://login.microsoftonline.com/{tenantId}/v2.0";

    builder.Services
        .AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = SmartJwtScheme;
            options.DefaultChallengeScheme = SmartJwtScheme;
        })
        .AddPolicyScheme(
            SmartJwtScheme,
            "Select JWT authentication scheme",
            options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authorization =
                        context.Request.Headers.Authorization.ToString();

                    if (!authorization.StartsWith(
                        "Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        return CustomJwtScheme;
                    }

                    var token = authorization["Bearer ".Length..].Trim();

                    try
                    {
                        var handler = new JwtSecurityTokenHandler();

                        if (handler.CanReadToken(token))
                        {
                            var issuer = handler.ReadJwtToken(token).Issuer;

                            if (issuer.Equals(
                                entraIssuer,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                return EntraJwtScheme;
                            }
                        }
                    }
                    catch
                    {
                        // Invalid token: let the custom JWT handler reject it.
                    }

                    return CustomJwtScheme;
                };
            })
        .AddJwtBearer(CustomJwtScheme)
        .AddJwtBearer(EntraJwtScheme, options =>
        {
            options.Authority =
                $"https://login.microsoftonline.com/{tenantId}/v2.0";

            options.Audience = entraAudience;

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = entraIssuer,

                ValidateAudience = true,
                ValidAudience = entraAudience
            };
        });

    builder.Services.AddAuthorization();

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("can-edit-quotes", policy =>
            policy.RequireAssertion(context =>
                context.User.FindAll(
                    "http://schemas.microsoft.com/identity/claims/scope")
                    .SelectMany(c => c.Value.Split(' '))
                    .Contains("quotes.write")
            ));

        options.AddPolicy("can-delete-own-quote", policy =>
            policy.AddRequirements(new CanDeleteQuoteRequirement()));
    });

    builder.Services.AddScoped<IAuthorizationHandler, CanDeleteQuoteHandler>();

    // Clock
    builder.Services.AddSingleton<IClock, SystemClock>();

    // Auth service
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
    builder.Services.AddSingleton<RefreshTokenRotationService>();

    // Liveness: GET /health answers "Healthy" once the app is up.
    builder.Services.AddHealthChecks();

    builder.Services.AddEndpointsApiExplorer();

    builder.Services.AddSwaggerGen(options =>
    {
        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Enter your JWT access token."
        });

        options.AddSecurityRequirement(document =>
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
    });


    var app = builder.Build();

    // First, so every later log line in the request (request summary,
    // unhandled-exception errors, endpoint logs) carries the same TraceId.
    app.UseTraceIdLogContext();

    // One summary line per request ("HTTP GET /api/quotes responded 200 in 12 ms").
    // Placed outside ExceptionMiddleware so it records the final status code.
    // Given the host's logger: by default it writes to the static Log.Logger,
    // which here is only the startup logger.
    // The summary is written after UseUserIdLogContext's scope has ended, so
    // UserId is added here too: it is the one line every request has
    // (a 401 or 403 logs nothing else).
    app.UseSerilogRequestLogging(options =>
    {
        options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            var userId = UserIdLogContextMiddleware.GetUserId(httpContext.User);

            if (userId is not null)
            {
                diagnosticContext.Set(UserIdLogContextMiddleware.PropertyName, userId);
            }
        };
    });

    app.UseMiddleware<ExceptionMiddleware>();

    // Apply migrations
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        await dbContext.Database.MigrateAsync();

        if (app.Environment.IsDevelopment())
        {
            await DbSeeder.SeedUserAsync(
                dbContext,
                builder.Configuration);

            await DbSeeder.SeedDemoCollectionAsync(dbContext);
        }
    }

    // Swagger
    app.UseSwagger();
    app.UseSwaggerUI();

    // Middleware
    app.UseAuthentication();

    // After authentication, which sets HttpContext.User: adds "UserId" to
    // every later log line, the authorization handlers' and endpoints' included.
    app.UseUserIdLogContext();

    app.UseAuthorization();

    // Endpoints
    app.MapAuthEndpoints();
    app.MapQuoteEndpoints();
    app.MapCollectionEndpoints();
    app.MapHealthChecks("/health");

    app.Run();
}
// WebApplicationFactory stops Program at Build() with HostAbortedException
// on purpose, so that one is not a crash.
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "QuotesApi terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }

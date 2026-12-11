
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

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    var keyVaultUri = builder.Configuration["KeyVault:Uri"];

    if (!string.IsNullOrWhiteSpace(keyVaultUri))
    {
        builder.Configuration.AddAzureKeyVault(
            new Uri(keyVaultUri),
            new DefaultAzureCredential());
    }

    // writeToProviders feeds OpenTelemetry's log exporter; preserveStaticLogger isolates test hosts.
    builder.Logging.ClearProviders();
    builder.Services.AddSerilog(
        (services, loggerConfiguration) => loggerConfiguration
            .ReadFrom.Configuration(services.GetRequiredService<IConfiguration>())
            .ReadFrom.Services(services)
            .Enrich.FromLogContext(),
        preserveStaticLogger: true,
        writeToProviders: true);

    // Tests turn OTLP off: no collector runs there, and shutdown would wait for one.
    var exportToOtlp = builder.Configuration.GetValue("Telemetry:ExportToOtlp", true);

    // UseAzureMonitor throws without a connection string, so it stays off in tests and local runs.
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
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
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
            options => options.IncludeFormattedMessage = true);
    }

    builder.Services.AddInfrastructure(builder.Configuration);

    // Retry + circuit breaker + timeout around the API's one outbound call: Entra ID metadata.
    builder.Services.AddEntraIdHttpClient(builder.Configuration);

    const string CustomJwtScheme = "CustomJwt";
    const string EntraJwtScheme = "EntraJwt";
    const string SmartJwtScheme = "SmartJwt";

    builder.Services
        .AddOptions<JwtOptions>()
        .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
        .ValidateOnStart();
    builder.Services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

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

    // JwtBearer fetches Entra's OIDC metadata and signing keys with its Backchannel.
    // Point it at the resilient client instead of a plain HttpClient.
    builder.Services
        .AddOptions<JwtBearerOptions>(EntraJwtScheme)
        .Configure<IHttpClientFactory>((options, httpClientFactory) =>
            options.Backchannel = httpClientFactory.CreateClient(
                ResilientHttpClientExtensions.EntraIdClient));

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

    builder.Services.AddSingleton<IClock, SystemClock>();

    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
    builder.Services.AddSingleton<RefreshTokenRotationService>();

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

    // First, so every later log line in the request carries the same TraceId.
    app.UseTraceIdLogContext();

    // Outside ExceptionMiddleware so it logs the final status code.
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

    app.UseSwagger();
    app.UseSwaggerUI();

    app.UseAuthentication();

    // Must follow UseAuthentication, which sets HttpContext.User.
    app.UseUserIdLogContext();

    app.UseAuthorization();

    app.MapAuthEndpoints();
    app.MapQuoteEndpoints();
    app.MapCollectionEndpoints();

    app.Run();
}
// WebApplicationFactory aborts the host with HostAbortedException on purpose; not a crash.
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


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
using Serilog;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Telemetry;

// Startup-only logger: records a crash before the host's own logger exists.
// The host builds its own Serilog logger from configuration below.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Logging: Serilog replaces the default logger. Levels, sinks and the
    // output template come from the "Serilog" section of appsettings.json.
    // preserveStaticLogger keeps each host's logger out of the static Log.Logger,
    // so integration tests that start several hosts don't replace each other's.
    builder.Services.AddSerilog(
        (services, loggerConfiguration) => loggerConfiguration
            .ReadFrom.Configuration(services.GetRequiredService<IConfiguration>())
            .ReadFrom.Services(services)
            .Enrich.FromLogContext(),
        preserveStaticLogger: true);

    // Tracing: one trace per request, with child spans for each EF Core query,
    // each outbound HttpClient call and our own QuotesApi spans.
    // The OTLP exporter sends to http://localhost:4317 unless
    // OTEL_EXPORTER_OTLP_ENDPOINT says otherwise (Jaeger or Aspire dashboard).
    // The trace id is the one Serilog already logs, so logs and traces match.
    // Tracing:ExportToOtlp=false turns export off (the test hosts do, as no
    // collector runs there and each host would wait for one on shutdown).
    var exportToOtlp = builder.Configuration.GetValue("Tracing:ExportToOtlp", true);

    builder.Services.AddOpenTelemetry()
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
        });

    // Infrastructure
    builder.Services.AddInfrastructure(builder.Configuration);

    // Authentication configuration
    const string CustomJwtScheme = "CustomJwt";
    const string EntraJwtScheme = "EntraJwt";
    const string SmartJwtScheme = "SmartJwt";

    // Validated once here: a missing or weak key stops startup.
    var jwtOptions = JwtOptions.FromConfiguration(builder.Configuration);
    builder.Services.AddSingleton(jwtOptions);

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
        .AddJwtBearer(CustomJwtScheme, options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,

                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,

                ValidateLifetime = true,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(jwtOptions.SigningKey),

                ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },

                ClockSkew = TimeSpan.Zero
            };
        })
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
    app.UseSerilogRequestLogging(options =>
        options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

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
        }
    }

    // Swagger
    app.UseSwagger();
    app.UseSwaggerUI();

    // Middleware
    app.UseAuthentication();
    app.UseAuthorization();

    // Endpoints
    app.MapAuthEndpoints();
    app.MapQuoteEndpoints();
    app.MapCollectionEndpoints();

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

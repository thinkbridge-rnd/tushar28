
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

var builder = WebApplication.CreateBuilder(args);

// Infrastructure
builder.Services.AddInfrastructure(builder.Configuration);

// Authentication configuration
const string CustomJwtScheme = "CustomJwt";
const string EntraJwtScheme = "EntraJwt";
const string SmartJwtScheme = "SmartJwt";

var jwtSettings = builder.Configuration.GetSection("Jwt");
var entraSettings = builder.Configuration.GetSection("EntraId");

var secretKey = jwtSettings["SecretKey"]
    ?? throw new InvalidOperationException("JWT SecretKey is missing.");

var keyBytes = Convert.FromBase64String(secretKey);

if (keyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "JWT signing key must contain at least 256 bits.");
}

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
            ValidIssuer = jwtSettings["Issuer"],

            ValidateAudience = true,
            ValidAudience = jwtSettings["Audience"],

            ValidateLifetime = true,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),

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

public partial class Program { }
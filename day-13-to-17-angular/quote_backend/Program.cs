using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Middleware;

const string ProxyOnlyPolicy = "proxy-only";
const string ProxyAppRole = "Quotes.ReadWrite";

var builder = WebApplication.CreateBuilder(args);

// ---------- Database: SQLite on a dev machine, Azure SQL everywhere else ----------

var connectionString = builder.Configuration.GetConnectionString("Quotes")
    ?? throw new InvalidOperationException("ConnectionStrings:Quotes is missing.");

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDbContext<QuotesDbContext>(options => options.UseSqlite(connectionString));
}
else
{
    // Azure SQL is reached with this app's managed identity. Refuse to start with a stored password.
    if (!string.IsNullOrEmpty(new SqlConnectionStringBuilder(connectionString).Password))
        throw new InvalidOperationException("ConnectionStrings:Quotes must not contain a password.");

    builder.Services.AddDbContext<QuotesDbContext>(options =>
        options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
}

// ---------- Auth: only the proxy's managed identity gets in ----------

// Issuer and audience come from Authentication:Schemes:Bearer in appsettings.json. The API holds
// no key or secret: it checks signatures with Entra's public keys.
builder.Services
    .AddAuthentication()
    .AddJwtBearer(options => options.MapInboundClaims = false); // keep Entra's claim name "roles"

// A managed identity token has app roles ("roles"), never user scopes ("scp").
builder.Services
    .AddAuthorizationBuilder()
    .AddPolicy(ProxyOnlyPolicy, policy => policy.RequireClaim("roles", ProxyAppRole));

// A paused serverless database takes up to a minute to wake. Rather than hang, answer 503 ("try
// again"): the client retries it, and by then the database is up. 25 s leaves room for this app's
// own cold start within the proxy's 40 s deadline.
builder.Services.AddRequestTimeouts(options => options.DefaultPolicy = new RequestTimeoutPolicy
{
    Timeout = TimeSpan.FromSeconds(25),
    TimeoutStatusCode = StatusCodes.Status503ServiceUnavailable
});

builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<QuotesDbContext>().Database.EnsureCreatedAsync();
}

app.UseMiddleware<ExceptionMiddleware>();
app.UseRequestTimeouts();
app.UseAuthentication();
app.UseAuthorization();

// Doesn't touch the database, so probes don't keep a serverless database awake.
app.MapHealthChecks("/health");
app.MapQuoteEndpoints(ProxyOnlyPolicy);

app.Run();

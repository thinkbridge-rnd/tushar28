using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Data;
using QuotesApi.Services;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Boots the real QuotesApi in memory. Only two things are swapped:
/// the database (a private in-memory SQLite connection) and IClock.
/// Everything else — routing, authentication, authorization,
/// validation, EF migrations — is the production code.
/// One factory is created per test, so every test gets a fresh database.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    // Test-only 256-bit signing key, so tests never depend on
    // user-secrets (absent in CI). Not used outside the test host.
    public const string TestJwtSecretKey =
        "dGVzdC1vbmx5LXNpZ25pbmcta2V5LWZvci1jaS0zMi1ieXRlcyE=";

    // An in-memory SQLite database lives only as long as its connection
    // stays open, so the factory owns the connection for the test's lifetime.
    private readonly SqliteConnection _connection =
        new("DataSource=:memory:");

    public FakeClock Clock { get; } =
        new(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));

    public QuotesApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": skips the dev seed user and user-secrets.
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", TestJwtSecretKey);

        // Keep test output readable: only warnings and errors from the app.
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");

        // No collector runs in tests: telemetry is still created, just not sent.
        builder.UseSetting("Telemetry:ExportToOtlp", "false");

        // Never reach Azure from tests, even when a developer has set a vault.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        builder.ConfigureTestServices(services =>
        {
            // Remove the file-based SQLite registration (EF Core 9+ keeps
            // the UseSqlite callback in IDbContextOptionsConfiguration).
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }
}

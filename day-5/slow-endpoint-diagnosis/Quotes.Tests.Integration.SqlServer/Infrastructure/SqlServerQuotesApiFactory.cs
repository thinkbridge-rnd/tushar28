using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Extensions;
using QuotesApi.Services;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

/// <summary>
/// Boots the real QuotesApi against the Testcontainers SQL Server.
///
/// The database is not swapped in test code: the factory only sets
/// Database:Provider = SqlServer and the container's connection string,
/// so the API's own provider switch (InfrastructureExtensions) and its
/// own startup migration (Program.cs) are what get tested.
/// The only service replaced is IClock.
/// </summary>
public sealed class SqlServerQuotesApiFactory : WebApplicationFactory<Program>
{
    // Test-only 256-bit signing key, so tests never depend on
    // user-secrets (absent in CI). Not used outside the test host.
    public const string TestJwtSecretKey =
        "dGVzdC1vbmx5LXNpZ25pbmcta2V5LWZvci1jaS0zMi1ieXRlcyE=";

    public static readonly DateTime DefaultNow =
        new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _connectionString;

    public SqlServerQuotesApiFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    public FakeClock Clock { get; } = new(DefaultNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": skips the dev seed user and user-secrets.
        builder.UseEnvironment("Testing");

        builder.UseSetting("Database:Provider", DatabaseProviders.SqlServer);
        builder.UseSetting("ConnectionStrings:SqlServer", _connectionString);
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
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }
}

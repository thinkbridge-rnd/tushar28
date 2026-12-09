using Microsoft.Data.SqlClient;
using Respawn;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

/// <summary>
/// Shared by every test in the "SqlServer" collection, so this runs
/// once per test run:
///
///   1. Start a real SQL Server 2022 container (Testcontainers).
///   2. Start the API on it. Program.cs applies the SQL Server
///      migrations on startup, exactly as in production.
///   3. Prepare Respawn, which empties the tables before each test.
///
/// When the last test finishes, the API host and the container are
/// disposed. If the test process crashes, Testcontainers' cleanup
/// container (Ryuk) removes the SQL Server container anyway.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string Image = "mcr.microsoft.com/mssql/server:2022-latest";

    private const string DatabaseName = "QuotesTests";

    private readonly MsSqlContainer _container = new MsSqlBuilder(Image).Build();

    private Respawner _respawner = null!;

    public SqlServerQuotesApiFactory Factory { get; private set; } = null!;

    /// <summary>
    /// Connection string to the test database (not master) inside the container.
    /// </summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        // Throws DockerUnavailableException straight away if Docker isn't running.
        await _container.StartAsync();

        // The container's connection string points at master; the API gets
        // its own database, which MigrateAsync creates on first startup.
        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName
        }.ConnectionString;

        Factory = new SqlServerQuotesApiFactory(ConnectionString);

        // Starting the server runs Program.cs, including Database.MigrateAsync().
        Factory.StartServer();

        // Respawn reads the schema once, after the migrations created it.
        // It deletes rows in foreign-key order and never touches the
        // migrations history, so the schema survives every reset.
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();

        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"],
            // Identity columns restart at 1 after each reset.
            WithReseed = true
        });
    }

    public async Task ResetDatabaseAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner.ResetAsync(connection);
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}

/// <summary>
/// Every test class that uses SQL Server joins this collection. xUnit then
/// shares one SqlServerFixture between them and runs them one at a time,
/// so tests never see each other's rows.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}

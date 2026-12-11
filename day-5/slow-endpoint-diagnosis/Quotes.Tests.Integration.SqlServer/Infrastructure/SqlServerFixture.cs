using Microsoft.Data.SqlClient;
using Respawn;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration.SqlServer.Infrastructure;

public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string Image = "mcr.microsoft.com/mssql/server:2022-latest";

    private const string DatabaseName = "QuotesTests";

    private readonly MsSqlContainer _container = new MsSqlBuilder(Image).Build();

    private Respawner _respawner = null!;

    public SqlServerQuotesApiFactory Factory { get; private set; } = null!;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        // The container's string points at master; MigrateAsync creates this database.
        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName
        }.ConnectionString;

        Factory = new SqlServerQuotesApiFactory(ConnectionString);

        Factory.StartServer();

        // Respawn reads the schema once, so it must be created after the migrations ran.
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();

        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"],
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

/// <summary>One shared fixture; xUnit runs this collection's tests one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}

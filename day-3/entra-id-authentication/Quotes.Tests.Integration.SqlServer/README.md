# Day 3 — Real SQL Server in CI with Testcontainers

[![CI](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml)

**Stack:** xUnit · FluentAssertions · Testcontainers.MsSql 4.17 · SQL Server 2022 (`mcr.microsoft.com/mssql/server:2022-latest`) · Respawn 7 · `WebApplicationFactory<Program>`

The SQLite integration tests (`Quotes.Tests.Integration`) are fast, but SQLite is not the database we deploy to. This project runs the API against a real SQL Server 2022 in a Docker container, so SQL Server–specific bugs fail here instead of in production. On its first run it found one (see [§3](#3-bug-caught-sql-server-only)).

| Test class | Covers | Tests |
|---|---|---|
| `Database/MigrationTests` | API runs on SQL Server 2022 through the provider switch; every SQL Server migration applied, no model changes missing a migration | 2 |
| `Smoke/QuoteSmokeTests` | create + get by id, paging newest-first (`OFFSET … FETCH`), delete | 3 |
| `Smoke/AuthSmokeTests` | login, refresh-token rotation and replay detection (explicit transaction) | 2 |
| `Smoke/CollectionSmokeTests` | create collection, add / list / remove item (composite key) | 1 |

## How it fits together

```
dotnet test
  └─ SqlServerFixture (once per run, shared by all test classes)
       1. Testcontainers starts SQL Server 2022 → connection string from the container
       2. SqlServerQuotesApiFactory starts the API with Database:Provider=SqlServer
          → Program.cs runs Database.MigrateAsync() on startup (SQL Server migrations)
       3. Respawn reads the schema
  └─ before each test: Respawn empties every table (except __EFMigrationsHistory)
  └─ each test seeds its own data
  └─ after the last test: API host and container disposed
```

The API change that makes this possible (`QuotesApi`): a `Database:Provider` setting (`Sqlite` default, `SqlServer`), and a `SqlServerAppDbContext` subclass with its **own migrations** in `Migrations/SqlServer`. The SQLite migrations hard-code SQLite column types (`TEXT`, `INTEGER`) and cannot be applied to SQL Server.

## 1. Testcontainers Fixture

`Infrastructure/SqlServerFixture.cs` — one SQL Server 2022 container per test run, started before any test and removed after the last one:

```csharp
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

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}
```

`Infrastructure/SqlServerQuotesApiFactory.cs` — the `WebApplicationFactory` override uses the Testcontainers connection string. The database registration is **not** replaced in test code; the factory only sets configuration, so the API's own provider switch and startup migration are what run:

```csharp
protected override void ConfigureWebHost(IWebHostBuilder builder)
{
    // Not "Development": skips the dev seed user and user-secrets.
    builder.UseEnvironment("Testing");

    builder.UseSetting("Database:Provider", DatabaseProviders.SqlServer);
    builder.UseSetting("ConnectionStrings:SqlServer", _connectionString);
    builder.UseSetting("Jwt:SecretKey", TestJwtSecretKey);

    // Keep test output readable: only warnings and errors from the app.
    builder.UseSetting("Logging:LogLevel:Default", "Warning");

    builder.ConfigureTestServices(services =>
    {
        services.RemoveAll<IClock>();
        services.AddSingleton<IClock>(Clock);
    });
}
```

`Infrastructure/SqlServerTestBase.cs` — every test class joins the `SqlServer` collection (xUnit runs them one at a time) and, before each test, gets empty tables, the default fake time and a fresh `HttpClient`:

```csharp
[Collection(SqlServerCollection.Name)]
public abstract class SqlServerTestBase : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await Fixture.ResetDatabaseAsync();
        Factory.Clock.UtcNow = SqlServerQuotesApiFactory.DefaultNow;
        Client = Factory.CreateClient();
    }
    // ... seeding helpers: SeedQuoteAsync, SeedUserAsync, WithDbContextAsync
}
```

## 2. GitHub Actions Workflow

No docker-compose file is needed: Testcontainers starts and removes the container from the test code, and GitHub's `ubuntu-latest` runner already has Docker.

These tests now run in the repo-wide `.github/workflows/ci.yml` (`ubuntu-latest`, Docker available). The standalone workflow originally submitted for this exercise, `.github/workflows/day-3-sqlserver-tests.yml`, is kept below for reference:

```yaml
name: SQL Server Integration Tests

on:
  push:
    branches: ["main"]
    paths:
      - "day-3/entra-id-authentication/**"
      - ".github/workflows/day-3-sqlserver-tests.yml"

  pull_request:
    branches: ["main"]
    paths:
      - "day-3/entra-id-authentication/**"
      - ".github/workflows/day-3-sqlserver-tests.yml"

env:
  TEST_PROJECT: day-3/entra-id-authentication/Quotes.Tests.Integration.SqlServer/Quotes.Tests.Integration.SqlServer.csproj
  SQLSERVER_IMAGE: mcr.microsoft.com/mssql/server:2022-latest

jobs:
  sqlserver-tests:
    # Must be Linux: the SQL Server image is a Linux container, and GitHub's
    # Windows runners cannot run Linux containers. Docker is preinstalled.
    runs-on: ubuntu-latest
    timeout-minutes: 20

    steps:
      - name: Checkout repository
        uses: actions/checkout@v4

      - name: Setup .NET 10
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: "10.0.x"

      # Optional: Testcontainers pulls the image itself. Pulling here first
      # shows the download time as its own step in the run log.
      - name: Pull SQL Server 2022 image
        run: docker pull --quiet "$SQLSERVER_IMAGE"

      - name: Restore dependencies
        run: dotnet restore "$TEST_PROJECT"

      - name: Build
        run: dotnet build "$TEST_PROJECT" --configuration Release --no-restore

      # The test fixture starts the SQL Server container, runs the tests
      # against it and removes it at the end.
      - name: Run SQL Server integration tests
        run: >
          dotnet test "$TEST_PROJECT" --configuration Release --no-build
          --logger "console;verbosity=normal"
          --logger "trx;LogFileName=sqlserver-tests.trx"
          --results-directory TestResults

      - name: Upload test results
        if: always()
        uses: actions/upload-artifact@v4
        with:
          name: sqlserver-test-results
          path: TestResults
```

**About image caching:** GitHub-hosted runners start clean on every run, so the 2.2 GB image is downloaded each time. There is no Docker layer cache to reuse between runs. A `docker save` + `actions/cache` step is usually slower than pulling from Microsoft's registry, so the workflow just pulls.

## 3. Bug Caught (SQL Server only)

The first run of `CollectionSmokeTests` failed on SQL Server. The same flow passes on SQLite:

```text
Expected add.StatusCode to be HttpStatusCode.NoContent {value: 204}, but found HttpStatusCode.InternalServerError {value: 500}.
Microsoft.Data.SqlClient.SqlException: Cannot insert explicit value for identity column in table 'CollectionItems' when IDENTITY_INSERT is set to OFF.
```

- **Cause:** `CollectionItems` has a composite key `(CollectionId, QuoteId)`. EF Core treated the `int` key column `QuoteId` as database-generated. SQLite ignores that on a composite key. SQL Server created `QuoteId int IDENTITY(1,1)`, then rejected every insert that supplied a real quote id. **Adding a quote to a collection would have returned 500 in production.**
- **Fix:** `.ValueGeneratedNever()` on `QuoteId` in `AppDbContext`. The SQLite migrations don't change.
- **A second SQL Server rule:** a follow-up migration could not fix it. EF refuses with *"To change the IDENTITY property of a column, the column needs to be dropped and recreated."* Because the SQL Server migrations had never been deployed, `InitialCreate` was regenerated from the fixed model. After a real deployment, this would have needed a hand-written migration that rebuilds the table and copies its data. Finding the bug before the first deploy avoided that.

## 4. Test Run Output — All Green

Command:

```powershell
dotnet test Quotes.Tests.Integration.SqlServer/Quotes.Tests.Integration.SqlServer.csproj --configuration Release --logger "console;verbosity=normal"
```

Output (local run, image already pulled; FluentAssertions license notice omitted):

```text
[xUnit.net 00:00:00.00] xUnit.net VSTest Adapter v3.1.5+1b188a7b0a (64-bit .NET 10.0.15)
[xUnit.net 00:00:01.91]   Discovering: Quotes.Tests.Integration.SqlServer
[xUnit.net 00:00:01.97]   Discovered:  Quotes.Tests.Integration.SqlServer
[xUnit.net 00:00:02.02]   Starting:    Quotes.Tests.Integration.SqlServer
  Passed Quotes.Tests.Integration.SqlServer.Database.MigrationTests.Startup_OnFreshDatabase_AppliesEverySqlServerMigration [245 ms]
  Passed Quotes.Tests.Integration.SqlServer.Database.MigrationTests.Api_RunsOnSqlServer2022_ThroughTheProviderSwitch [321 ms]
  Passed Quotes.Tests.Integration.SqlServer.Smoke.QuoteSmokeTests.DeleteQuote_ByOwner_Returns204AndRemovesRow [750 ms]
  Passed Quotes.Tests.Integration.SqlServer.Smoke.QuoteSmokeTests.CreateThenGetById_ReturnsTheSameQuote [170 ms]
  Passed Quotes.Tests.Integration.SqlServer.Smoke.QuoteSmokeTests.GetQuotes_ReturnsRequestedPageNewestFirst [96 ms]
  Passed Quotes.Tests.Integration.SqlServer.Smoke.CollectionSmokeTests.Collection_CreateAddListRemove_Works [281 ms]
  Passed Quotes.Tests.Integration.SqlServer.Smoke.AuthSmokeTests.Login_WithCorrectPassword_Returns200AndStoresRefreshToken [709 ms]
[xUnit.net 00:00:34.18]   Finished:    Quotes.Tests.Integration.SqlServer
  Passed Quotes.Tests.Integration.SqlServer.Smoke.AuthSmokeTests.Refresh_WhenRotatedTokenIsReplayed_RevokesWholeFamily [722 ms]
Test Run Successful.
Total tests: 8
     Passed: 8
 Total time: 36.6664 Seconds
```

| Metric | Value |
|---|---|
| Total tests | 8 |
| Passed | **8** ✅ |
| Failed | 0 |
| Total time | **36.7 s**, almost all SQL Server container startup; the tests themselves take ~3 s |
| Image pull (one-time locally, every run in CI) | 2.2 GB in 106 s on the local machine |

## Running Locally

1. Start Docker Desktop (Linux containers / WSL 2). SQL Server needs at least 2 GB of RAM available to Docker.
2. Optional, one time only: `docker pull mcr.microsoft.com/mssql/server:2022-latest`
3. Run:

```powershell
dotnet test Quotes.Tests.Integration.SqlServer/Quotes.Tests.Integration.SqlServer.csproj
```

If Docker is not running, the fixture fails immediately with Testcontainers' `DockerUnavailableException`. The container is removed when the run ends; if the process crashes, Testcontainers' Ryuk container removes it.

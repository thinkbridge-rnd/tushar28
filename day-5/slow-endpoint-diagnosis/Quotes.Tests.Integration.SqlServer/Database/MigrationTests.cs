using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.SqlServer.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration.SqlServer.Database;

public class MigrationTests(SqlServerFixture fixture) : SqlServerTestBase(fixture)
{
    [Fact]
    public async Task Api_RunsOnSqlServer2022_ThroughTheProviderSwitch()
    {
        // Arrange: the fixture started the API with Database:Provider = SqlServer.

        await WithDbContextAsync(async db =>
        {
            // Act
            var version = await db.Database
                .SqlQueryRaw<string>("SELECT @@VERSION AS [Value]")
                .SingleAsync();

            // Assert: the real provider, the real context, the real server.
            db.Database.IsSqlServer().Should().BeTrue();
            db.Should().BeOfType<SqlServerAppDbContext>();
            version.Should().Contain("Microsoft SQL Server 2022");
        });
    }

    [Fact]
    public async Task Startup_OnFreshDatabase_AppliesEverySqlServerMigration()
    {
        // Arrange: Program.cs ran Database.MigrateAsync() when the host started.

        await WithDbContextAsync(async db =>
        {
            // Act
            var applied = await db.Database.GetAppliedMigrationsAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();

            // Assert: the SQL Server migration set, fully applied,
            // and the model has nothing that is missing a migration.
            applied.Should().NotBeEmpty()
                .And.Equal(db.Database.GetMigrations());
            pending.Should().BeEmpty();
            db.Database.HasPendingModelChanges().Should().BeFalse();
        });
    }
}

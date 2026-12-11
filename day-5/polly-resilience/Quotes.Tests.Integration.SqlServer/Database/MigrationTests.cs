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
        await WithDbContextAsync(async db =>
        {
            var version = await db.Database
                .SqlQueryRaw<string>("SELECT @@VERSION AS [Value]")
                .SingleAsync();

            db.Database.IsSqlServer().Should().BeTrue();
            db.Should().BeOfType<SqlServerAppDbContext>();
            version.Should().Contain("Microsoft SQL Server 2022");
        });
    }

    [Fact]
    public async Task Startup_OnFreshDatabase_AppliesEverySqlServerMigration()
    {
        await WithDbContextAsync(async db =>
        {
            var applied = await db.Database.GetAppliedMigrationsAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();

            applied.Should().NotBeEmpty()
                .And.Equal(db.Database.GetMigrations());
            pending.Should().BeEmpty();
            db.Database.HasPendingModelChanges().Should().BeFalse();
        });
    }
}

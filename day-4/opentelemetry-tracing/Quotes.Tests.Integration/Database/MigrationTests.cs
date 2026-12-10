using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;

namespace Quotes.Tests.Integration.Database;

public class MigrationTests : IntegrationTestBase
{
    [Fact]
    public async Task Startup_OnFreshDatabase_AppliesEveryMigrationAndStartsEmpty()
    {
        // Arrange: the host has already started and run Program.cs.

        await WithDbContextAsync(async db =>
        {
            // Act
            var applied = await db.Database.GetAppliedMigrationsAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();

            // Assert
            applied.Should().Equal(db.Database.GetMigrations());
            applied.Should().Contain(m => m.EndsWith("_AddQuoteOwnerId"));
            pending.Should().BeEmpty();
            (await db.Quotes.CountAsync()).Should().Be(0);
            (await db.Users.CountAsync()).Should().Be(0);
        });
    }
}

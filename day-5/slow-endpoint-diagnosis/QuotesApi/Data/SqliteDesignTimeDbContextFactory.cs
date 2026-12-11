using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

/// <summary>
/// Used only by the dotnet-ef tool, for the SQLite migrations in Migrations/.
///
/// It must exist alongside SqlServerDesignTimeDbContextFactory: without an
/// exact factory for AppDbContext, dotnet-ef would use the SQL Server
/// factory (SqlServerAppDbContext is an AppDbContext) and write SQLite
/// migrations with SQL Server types.
/// </summary>
public class SqliteDesignTimeDbContextFactory
    : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=quotes.db")
            .Options;

        return new AppDbContext(options);
    }
}

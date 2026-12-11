using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

/// <summary>Required, or dotnet-ef would use the SQL Server factory for SQLite migrations.</summary>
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

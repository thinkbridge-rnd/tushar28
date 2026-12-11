using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

/// <summary>dotnet-ef only; adding a migration never connects, so the connection string is a placeholder.</summary>
public class SqlServerDesignTimeDbContextFactory
    : IDesignTimeDbContextFactory<SqlServerAppDbContext>
{
    public SqlServerAppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SqlServerAppDbContext>()
            .UseSqlServer("Server=localhost;Database=QuotesDesignTime;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        return new SqlServerAppDbContext(options);
    }
}

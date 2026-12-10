using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

/// <summary>
/// Used only by the dotnet-ef tool, to create SQL Server migrations:
///
///   dotnet ef migrations add &lt;Name&gt; --context SqlServerAppDbContext
///       --output-dir Migrations/SqlServer
///
/// Adding a migration never opens a connection, so the connection string
/// here is a placeholder. The real one comes from configuration at runtime.
/// </summary>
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

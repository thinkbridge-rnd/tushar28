using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Data;

/// <summary>Separate context type so SQL Server gets its own migrations, apart from SQLite's.</summary>
public class SqlServerAppDbContext : AppDbContext
{
    public SqlServerAppDbContext(DbContextOptions<SqlServerAppDbContext> options)
        : base(options)
    {
    }
}

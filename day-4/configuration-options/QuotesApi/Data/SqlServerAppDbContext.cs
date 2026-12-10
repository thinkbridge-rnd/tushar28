using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Data;

/// <summary>
/// The same model as AppDbContext, used when Database:Provider is
/// "SqlServer". It exists only so SQL Server gets its own migrations
/// (Migrations/SqlServer): the SQLite migrations hard-code SQLite column
/// types (TEXT, INTEGER) and cannot be applied to SQL Server.
/// EF Core picks migrations by context type, so the two sets never mix.
/// The rest of the app keeps depending on AppDbContext.
/// </summary>
public class SqlServerAppDbContext : AppDbContext
{
    public SqlServerAppDbContext(DbContextOptions<SqlServerAppDbContext> options)
        : base(options)
    {
    }
}

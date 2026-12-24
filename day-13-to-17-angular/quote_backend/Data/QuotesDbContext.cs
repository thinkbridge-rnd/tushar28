using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class QuotesDbContext(DbContextOptions<QuotesDbContext> options) : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The list endpoint's sort order: newest first.
        modelBuilder.Entity<Quote>()
            .HasIndex(q => new { q.CreatedAt, q.Id })
            .IsDescending();
    }
}

/// <summary>
/// `dotnet ef` always targets SQL Server, so the migrations match Azure SQL.
/// Local SQLite is created straight from the model and has no migrations.
/// </summary>
public class QuotesDbContextFactory : IDesignTimeDbContextFactory<QuotesDbContext>
{
    public QuotesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<QuotesDbContext>().UseSqlServer().Options);
}

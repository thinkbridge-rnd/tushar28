using Microsoft.EntityFrameworkCore;

namespace QuotesApi;

// Same schema as Day 11 (day-11/slow-endpoint-profiling/QuotesApi), mapped to
// the same QuotesPerfDb. No migrations here: the tables and
// IX_Quotes_AuthorId_CreatedAt already exist.
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Author> Authors => Set<Author>();

    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Author>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.KnownFor).HasMaxLength(200);
        });

        modelBuilder.Entity<Quote>()
            .HasOne<Author>()
            .WithMany()
            .HasForeignKey(x => x.AuthorId);

        modelBuilder.Entity<Quote>()
            .HasIndex(x => new { x.AuthorId, x.CreatedAt }, "IX_Quotes_AuthorId_CreatedAt")
            .IsDescending(false, true);
    }
}

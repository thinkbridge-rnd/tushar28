using Microsoft.EntityFrameworkCore;

namespace QuotesApi;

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

        // EF Core indexes every foreign key by convention. The InitialCreate
        // migration leaves IX_Quotes_AuthorId out on purpose: it is the
        // "missing index" being profiled.
        modelBuilder.Entity<Quote>()
            .HasOne<Author>()
            .WithMany()
            .HasForeignKey(x => x.AuthorId);

        // Day 11 fix (AddQuotesAuthorIdCreatedAtIndex migration): seek on the
        // author and read their quotes already newest-first, so "latest 3" needs
        // no sort and the count reads only that author's index rows.
        modelBuilder.Entity<Quote>()
            .HasIndex(x => new { x.AuthorId, x.CreatedAt }, "IX_Quotes_AuthorId_CreatedAt")
            .IsDescending(false, true);
    }
}

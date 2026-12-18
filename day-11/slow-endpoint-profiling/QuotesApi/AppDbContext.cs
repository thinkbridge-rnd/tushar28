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
    }
}


using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Quote>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Author)
                .IsRequired()
                .HasMaxLength(Quote.AuthorMaxLength);

            // Text has no setter; EF Core reads and writes _text directly.
            entity.Property(x => x.Text)
                .HasField("_text")
                .UsePropertyAccessMode(PropertyAccessMode.Field)
                .IsRequired()
                .HasMaxLength(Quote.TextMaxLength);

            entity.Property(x => x.CreatedAt)
                .IsRequired();

            entity.Property(x => x.IsDeleted)
                .IsRequired();
        });

        modelBuilder.Entity<Collection>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(80);

            entity.Property(x => x.OwnerId)
                .IsRequired();

            // Configure the owned CollectionItem value objects
            entity.Navigation(x => x.Items)
                .HasField("_items")
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.OwnsMany(x => x.Items, item =>
            {
                item.ToTable("CollectionItems");

                item.WithOwner()
                    .HasForeignKey("CollectionId");

                item.Property(x => x.QuoteId)
                    .IsRequired();

                item.Property(x => x.AddedAt)
                    .IsRequired();

                // Prevent duplicate QuoteIds within a collection
                item.HasKey("CollectionId", "QuoteId");
            });
        });
    }
}

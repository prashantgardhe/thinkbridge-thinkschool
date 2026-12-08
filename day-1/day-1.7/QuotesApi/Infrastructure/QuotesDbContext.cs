using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;
using QuotesApi.Domain.ValueObjects;

namespace QuotesApi.Infrastructure;

public sealed class QuotesDbContext(DbContextOptions<QuotesDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Collection> Collections => Set<Collection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var quote = modelBuilder.Entity<Quote>();

        quote.ToTable("Quotes");
        quote.HasKey(x => x.Id);
        quote.Property(x => x.Author).IsRequired().HasMaxLength(100);
        quote.Property(x => x.Text).IsRequired().HasMaxLength(1000);

        var collection = modelBuilder.Entity<Collection>();

        collection.ToTable("Collections");
        collection.HasKey(x => x.Id);

        collection.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(80);

        collection.Property(x => x.OwnerId)
            .IsRequired();

        collection.OwnsMany(x => x.Items, item =>
        {
            item.ToTable("CollectionItems");

            item.WithOwner()
                .HasForeignKey("CollectionId");

            item.Property(x => x.QuoteId)
            .IsRequired()
            .ValueGeneratedNever();

            item.Property<int>("CollectionId")
                .ValueGeneratedNever();

            item.Property(x => x.AddedAt)
                .IsRequired();

            item.HasKey("CollectionId", nameof(CollectionItem.QuoteId));
        });

        collection.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

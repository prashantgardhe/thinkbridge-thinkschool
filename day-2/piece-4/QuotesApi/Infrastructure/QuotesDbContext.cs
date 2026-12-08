using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class QuotesDbContext(DbContextOptions<QuotesDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var quote = modelBuilder.Entity<Quote>();
        quote.ToTable("Quotes");
        quote.HasKey(x => x.Id);
        quote.Property(x => x.Author).IsRequired().HasMaxLength(Quote.AuthorMaxLength);
        quote.Property(x => x.Text).IsRequired().HasMaxLength(Quote.TextMaxLength);
        quote.Property(x => x.IsDeleted).IsRequired();

        // Soft-deleted quotes are invisible to every normal query.
        quote.HasQueryFilter(x => !x.IsDeleted);
    }
}

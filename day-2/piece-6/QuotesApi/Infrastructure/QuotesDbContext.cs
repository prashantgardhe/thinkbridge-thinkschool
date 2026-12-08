using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class QuotesDbContext(DbContextOptions<QuotesDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<User> Users => Set<User>();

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

        var user = modelBuilder.Entity<User>();
        user.ToTable("Users");
        user.HasKey(x => x.Id);
        user.Property(x => x.Email).IsRequired().HasMaxLength(User.EmailMaxLength);
        user.HasIndex(x => x.Email).IsUnique();
        user.Property(x => x.PasswordHash).IsRequired().HasMaxLength(100); // BCrypt hashes are 60 chars
    }
}

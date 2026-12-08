using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

#nullable disable

namespace QuotesApi.Migrations;

[DbContext(typeof(QuotesDbContext))]
public partial class QuotesDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0");
        modelBuilder.Entity<Quote>(entity =>
        {
            entity.ToTable("Quotes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                .ValueGeneratedOnAdd()
                .HasColumnType("INTEGER");
            entity.Property(e => e.Author)
                .IsRequired()
                .HasMaxLength(100)
                .HasColumnType("TEXT");
            entity.Property(e => e.Text)
                .IsRequired()
                .HasMaxLength(1000)
                .HasColumnType("TEXT");
        });
    }
}

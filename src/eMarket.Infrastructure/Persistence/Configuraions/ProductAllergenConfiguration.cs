
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Catalog.Nutrition;

public sealed class ProductAllergenConfiguration
    : IEntityTypeConfiguration<ProductAllergen>
{
    public void Configure(EntityTypeBuilder<ProductAllergen> builder)
    {
        builder.ToTable("ProductAllergens");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ProductId)
            .HasConversion(
                id => id.Value,
                value => ProductId.Create(value))
            .IsRequired();

        builder.Property(x => x.Allergen)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.Presence)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.Source)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.SourceTag)
            .HasMaxLength(200);

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.HasIndex(x => new { x.ProductId, x.Allergen })
            .IsUnique();

        builder.HasOne<Product>()
            .WithMany(x => x.Allergens)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Catalog;

public sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.ToTable("ProductImages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ProductId)
            .HasConversion(id => id.Value, value => ProductId.Create(value))
            .IsRequired();
        builder.Property(x => x.ImageUrl)
            .HasMaxLength(2048)
            .IsRequired();
        builder.Property(x => x.AltText)
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.DisplayOrder).IsRequired();
        builder.Property(x => x.IsPrimary).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.HasIndex(x => new { x.ProductId, x.DisplayOrder }).IsUnique();
        builder.HasIndex(x => x.ProductId);
    }
}
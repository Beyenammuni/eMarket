using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Catalog;

public sealed class ProductReviewConfiguration : IEntityTypeConfiguration<ProductReview>
{
    public void Configure(EntityTypeBuilder<ProductReview> builder)
    {
        builder.ToTable("ProductReviews");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.ProductId)
            .HasConversion(id => id.Value, value => ProductId.Create(value))
            .IsRequired();

        builder.Property(x => x.CustomerId)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();

        builder.Property(x => x.OrderId)
            .HasConversion(id => id.Value, value => OrderId.Create(value))
            .IsRequired();
        builder.Property(x => x.Rating).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(120);
        builder.Property(x => x.Comment).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .HasPrincipalKey(x => x.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.ProductId, x.CustomerId, x.OrderId })
            .IsUnique();

        builder.HasIndex(x => new { x.ProductId, x.CreatedAt });
    }
}
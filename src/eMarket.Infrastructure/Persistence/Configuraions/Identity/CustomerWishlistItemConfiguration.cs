using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Wishlist;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Identity;

public sealed class CustomerWishlistItemConfiguration
    : IEntityTypeConfiguration<CustomerWishlistItem>
{
    public void Configure(EntityTypeBuilder<CustomerWishlistItem> builder)
    {
        builder.ToTable("CustomerWishlistItems");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CustomerId)
            .HasConversion(
                id => id.Value,
                value => UserId.Create(value))
            .IsRequired();

        builder.Property(x => x.ProductId)
            .HasConversion(
                id => id.Value,
                value => ProductId.Create(value))
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(x => new { x.CustomerId, x.ProductId })
            .IsUnique();

        builder.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

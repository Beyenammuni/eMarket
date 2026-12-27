using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Businesses;

public sealed class ProducerSupplyOfferConfiguration : IEntityTypeConfiguration<ProducerSupplyOffer>
{
    public void Configure(EntityTypeBuilder<ProducerSupplyOffer> builder)
    {
        builder.ToTable("ProducerSupplyOffers", table =>
        {
            table.HasCheckConstraint("CK_ProducerSupplyOffers_Values",
                "[AvailableUnits] >= 0 AND [UnitPrice] > 0 AND [LeadTimeDays] >= 0");
            table.HasCheckConstraint("CK_ProducerSupplyOffers_ProcurementTerms",
                "([MinimumOrderQuantity] IS NULL OR [MinimumOrderQuantity] > 0) AND ([OrderMultipleUnits] IS NULL OR [OrderMultipleUnits] > 0)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ProducerBusinessId)
            .HasConversion(id => id.Value, value => BusinessId.Create(value)).IsRequired();
        builder.Property(x => x.ProductId)
            .HasConversion(id => id.Value, value => ProductId.Create(value)).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.AvailableUnits).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(10).IsRequired();
        builder.Property(x => x.LeadTimeDays).IsRequired();
        builder.Property(x => x.MinimumOrderQuantity);
        builder.Property(x => x.OrderMultipleUnits);
        builder.Property(x => x.IsLocal).IsRequired();
        builder.Property(x => x.IsVerified).IsRequired();
        builder.Property(x => x.VerifiedAtUtc);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<Business>().WithMany().HasForeignKey(x => x.ProducerBusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany()
            .HasForeignKey(x => new { x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.ProductId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProducerBusinessId, x.ProductId })
            .IsUnique().HasFilter("[VariantId] IS NULL");
        builder.HasIndex(x => new { x.ProducerBusinessId, x.ProductId, x.VariantId })
            .IsUnique().HasFilter("[VariantId] IS NOT NULL");
        builder.HasIndex(x => new { x.ProductId, x.IsVerified, x.AvailableUnits });
    }
}

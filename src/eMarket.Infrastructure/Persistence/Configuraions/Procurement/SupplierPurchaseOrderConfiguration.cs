using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Procurement;

public sealed class SupplierPurchaseOrderConfiguration : IEntityTypeConfiguration<SupplierPurchaseOrder>
{
    public void Configure(EntityTypeBuilder<SupplierPurchaseOrder> builder)
    {
        builder.ToTable("SupplierPurchaseOrders", table =>
        {
            table.HasCheckConstraint("CK_SupplierPurchaseOrders_Units",
                "[OrderedUnits] > 0 AND [ReceivedUnits] >= 0 AND [ReceivedUnits] <= [OrderedUnits]");
            table.HasCheckConstraint("CK_SupplierPurchaseOrders_Amounts",
                "[UnitPriceSnapshot] > 0 AND [OrderedAmount] >= 0 AND [ReceivedAmount] >= 0 AND [PlatformCommissionAmount] >= 0 AND [SupplierPayableAmount] >= 0");
            table.HasCheckConstraint("CK_SupplierPurchaseOrders_CommissionRate",
                "[CommissionRateSnapshot] >= 0 AND [CommissionRateSnapshot] <= 100");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BuyerBusinessId).HasConversion(x => x.Value, x => BusinessId.Create(x)).IsRequired();
        builder.Property(x => x.DestinationBranchId).HasConversion(x => x.Value, x => BranchId.Create(x)).IsRequired();
        builder.Property(x => x.SupplierBusinessId).HasConversion(x => x.Value, x => BusinessId.Create(x)).IsRequired();
        builder.Property(x => x.ProductId).HasConversion(x => x.Value, x => ProductId.Create(x)).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.SupplyOfferId).IsRequired();
        builder.Property(x => x.CommissionPolicyId).IsRequired();
        builder.Property(x => x.OrderedUnits).IsRequired();
        builder.Property(x => x.ReceivedUnits).IsRequired();
        builder.Property(x => x.UnitPriceSnapshot).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(10).IsRequired();
        builder.Property(x => x.OrderedAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.ReceivedAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.CommissionRateSnapshot).HasPrecision(5, 2).IsRequired();
        builder.Property(x => x.PlatformCommissionAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.SupplierPayableAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.ExpectedArrivalAtUtc).IsRequired();
        builder.Property(x => x.SupplierCommittedArrivalAtUtc);
        builder.Property(x => x.EtaRevision).IsRequired();
        builder.Property(x => x.AcceptedAtUtc);
        builder.Property(x => x.CompletedAtUtc);
        builder.Property(x => x.PaymentConfirmedAtUtc);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne<Business>().WithMany().HasForeignKey(x => x.BuyerBusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.DestinationBranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Business>().WithMany().HasForeignKey(x => x.SupplierBusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany()
            .HasForeignKey(x => new { x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.ProductId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProducerSupplyOffer>().WithMany().HasForeignKey(x => x.SupplyOfferId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<B2BCommissionPolicy>().WithMany().HasForeignKey(x => x.CommissionPolicyId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.BuyerBusinessId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.SupplierBusinessId, x.Status, x.CreatedAtUtc });
        builder.HasIndex(x => x.SupplyOfferId);
        builder.HasIndex(x => x.CommissionPolicyId);
    }
}

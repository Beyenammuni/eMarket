using eMarket.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Payments;

public sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("PaymentAllocations", table =>
        {
            table.HasTrigger("TR_PaymentAllocations_Immutable");
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint("CK_PaymentAllocations_Reference",
                "([OrderId] IS NOT NULL AND [PurchaseOrderId] IS NULL AND ([OrderItemId] IS NOT NULL OR [ProviderBasketItemId] = [OrderId])) OR " +
                "([OrderId] IS NULL AND [OrderItemId] IS NULL AND [PurchaseOrderId] IS NOT NULL)");
            table.HasCheckConstraint("CK_PaymentAllocations_Balance",
                "[OriginalCommissionRate] BETWEEN 0 AND 100 AND [CommissionAmount] >= 0 AND [SellerAmount] >= 0 AND [GrossAmount] = [CommissionAmount] + [SellerAmount]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.PaymentId).HasConversion(id => id.Value, value => PaymentId.Create(value));
        builder.HasAlternateKey(x => new { x.PaymentId, x.Id });
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.GrossAmount).HasPrecision(18, 2);
        builder.Property(x => x.CommissionAmount).HasPrecision(18, 2);
        builder.Property(x => x.SellerAmount).HasPrecision(18, 2);
        builder.Property(x => x.OriginalCommissionRate).HasPrecision(5, 2);
        builder.HasIndex(x => new { x.PaymentId, x.OrderId, x.OrderItemId }).IsUnique()
            .HasFilter("[OrderItemId] IS NOT NULL");
        builder.HasIndex(x => new { x.PaymentId, x.OrderId }).IsUnique()
            .HasFilter("[OrderId] IS NOT NULL AND [OrderItemId] IS NULL");
        builder.HasIndex(x => new { x.PaymentId, x.PurchaseOrderId }).IsUnique()
            .HasFilter("[PurchaseOrderId] IS NOT NULL");
    }
}

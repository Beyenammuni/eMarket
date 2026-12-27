using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Procurement;

public sealed class SupplierPurchaseOrderReceiptConfiguration : IEntityTypeConfiguration<SupplierPurchaseOrderReceipt>
{
    public void Configure(EntityTypeBuilder<SupplierPurchaseOrderReceipt> builder)
    {
        builder.ToTable("SupplierPurchaseOrderReceipts", table =>
            table.HasCheckConstraint("CK_SupplierPurchaseOrderReceipts_Quantity", "[Quantity] > 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SupplierPurchaseOrderId).IsRequired();
        builder.Property(x => x.InventoryLotId).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Quantity).IsRequired();
        builder.Property(x => x.LotCode).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ExpiryDate).HasColumnType("date");
        builder.Property(x => x.StorageCondition).HasMaxLength(500);
        builder.Property(x => x.ReceivedAtUtc).IsRequired();

        builder.HasOne<SupplierPurchaseOrder>().WithMany()
            .HasForeignKey(x => x.SupplierPurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany()
            .HasForeignKey(x => x.InventoryLotId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SupplierPurchaseOrderId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => x.InventoryLotId).IsUnique();
        builder.HasIndex(x => new { x.SupplierPurchaseOrderId, x.ReceivedAtUtc });
    }
}

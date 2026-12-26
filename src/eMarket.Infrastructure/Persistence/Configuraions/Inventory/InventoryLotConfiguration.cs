using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Inventory.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Inventory;

public sealed class InventoryLotConfiguration : IEntityTypeConfiguration<InventoryLot>
{
    public void Configure(EntityTypeBuilder<InventoryLot> builder)
    {
        builder.ToTable("InventoryLots", table =>
        {
            table.HasCheckConstraint("CK_InventoryLots_Quantities",
                "[QuantityReceived] > 0 AND [QuantityRemaining] >= 0 AND [ReservedQuantity] >= 0 AND [ReservedQuantity] <= [QuantityRemaining] AND [QuantityRemaining] <= [QuantityReceived]");
            table.HasCheckConstraint("CK_InventoryLots_Cost",
                "([UnitCost] IS NULL AND [CostCurrency] IS NULL) OR ([UnitCost] >= 0 AND [CostCurrency] IS NOT NULL AND LEN([CostCurrency]) = 3)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BranchId)
            .HasConversion(id => id.Value, value => BranchId.Create(value)).IsRequired();
        builder.Property(x => x.ProductId)
            .HasConversion(id => id.Value, value => ProductId.Create(value)).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.LotCode).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ReceivedAtUtc).IsRequired();
        builder.Property(x => x.ExpiryDate).HasColumnType("date");
        builder.Property(x => x.QuantityReceived).IsRequired();
        builder.Property(x => x.QuantityRemaining).IsRequired();
        builder.Property(x => x.ReservedQuantity).IsRequired();
        builder.Property(x => x.StorageCondition).HasMaxLength(500);
        builder.Property(x => x.UnitCost).HasPrecision(18, 2);
        builder.Property(x => x.CostCurrency).HasMaxLength(3);
        builder.Property(x => x.StorageVerifiedAtUtc);
        builder.Property(x => x.IsBlocked).IsRequired();
        builder.Property(x => x.BlockReason).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany()
            .HasForeignKey(x => new { x.ProductId, x.VariantId })
            .HasPrincipalKey(x => new { x.ProductId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.BranchId, x.ProductId, x.ExpiryDate });
        builder.HasIndex(x => new { x.BranchId, x.LotCode }).IsUnique();
        builder.HasIndex(x => x.ProductId);
    }
}

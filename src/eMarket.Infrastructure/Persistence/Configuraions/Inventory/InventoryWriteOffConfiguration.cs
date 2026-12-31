using eMarket.Domain.Inventory.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Inventory;

public sealed class InventoryWriteOffConfiguration : IEntityTypeConfiguration<InventoryWriteOff>
{
    public void Configure(EntityTypeBuilder<InventoryWriteOff> builder)
    {
        builder.ToTable("InventoryWriteOffs", table =>
        {
            table.HasCheckConstraint("CK_InventoryWriteOffs_Quantity", "[Quantity] > 0");
            table.HasCheckConstraint("CK_InventoryWriteOffs_Reason", "[Reason] BETWEEN 1 AND 5");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BusinessId).IsRequired();
        builder.Property(x => x.RequestId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.InventoryLotId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.ActorUserId).IsRequired();
        builder.Property(x => x.Quantity).IsRequired();
        builder.Property(x => x.Reason).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasIndex(x => new { x.BusinessId, x.RequestId }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.CreatedAtUtc });
        builder.HasIndex(x => x.InventoryLotId);
    }
}

using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Inventory;

public sealed class OrderLotAllocationConfiguration : IEntityTypeConfiguration<OrderLotAllocation>
{
    public void Configure(EntityTypeBuilder<OrderLotAllocation> builder)
    {
        builder.ToTable("OrderLotAllocations", table =>
            table.HasCheckConstraint("CK_OrderLotAllocations_Quantity", "[Quantity] > 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.OrderId)
            .HasConversion(id => id.Value, value => OrderId.Create(value)).IsRequired();
        builder.Property(x => x.BranchId)
            .HasConversion(id => id.Value, value => BranchId.Create(value)).IsRequired();
        builder.Property(x => x.ProductId)
            .HasConversion(id => id.Value, value => ProductId.Create(value)).IsRequired();
        builder.Property(x => x.LotId).IsRequired();
        builder.Property(x => x.Quantity).IsRequired();
        builder.Property(x => x.AllocatedAtUtc).IsRequired();
        builder.Property(x => x.RestoredAtUtc);

        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrderId, x.LotId }).IsUnique();
        builder.HasIndex(x => x.LotId);
    }
}

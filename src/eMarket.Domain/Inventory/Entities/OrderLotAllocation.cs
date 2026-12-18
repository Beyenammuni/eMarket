using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Sales.Orders.ValueObjects;

namespace eMarket.Domain.Inventory.Entities;

public sealed class OrderLotAllocation
{
    private OrderLotAllocation() { }

    private OrderLotAllocation(Guid id, OrderId orderId, InventoryLot lot, int quantity, DateTime allocatedAtUtc)
    {
        Id = id;
        OrderId = orderId;
        LotId = lot.Id;
        BranchId = lot.BranchId;
        ProductId = lot.ProductId;
        Quantity = quantity;
        AllocatedAtUtc = allocatedAtUtc;
    }

    public Guid Id { get; private set; }
    public OrderId OrderId { get; private set; } = default!;
    public Guid LotId { get; private set; }
    public BranchId BranchId { get; private set; } = default!;
    public ProductId ProductId { get; private set; } = default!;
    public int Quantity { get; private set; }
    public DateTime AllocatedAtUtc { get; private set; }
    public DateTime? RestoredAtUtc { get; private set; }

    public static OrderLotAllocation Create(OrderId orderId, InventoryLot lot, int quantity, DateTime allocatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(orderId);
        ArgumentNullException.ThrowIfNull(lot);
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (allocatedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Allocation timestamp must be UTC.", nameof(allocatedAtUtc));
        return new OrderLotAllocation(Guid.NewGuid(), orderId, lot, quantity, allocatedAtUtc);
    }

    public void MarkRestored(DateTime restoredAtUtc)
    {
        if (restoredAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Restoration timestamp must be UTC.", nameof(restoredAtUtc));
        if (RestoredAtUtc.HasValue)
            throw new InvalidOperationException("This lot allocation has already been restored.");
        RestoredAtUtc = restoredAtUtc;
    }
}

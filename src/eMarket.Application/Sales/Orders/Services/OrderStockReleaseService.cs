using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.Entities;
using eMarket.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Sales.Orders.Services;

public sealed class OrderStockReleaseService
{
    private readonly IBusinessDbContext _businessDbContext;
    private readonly IUnitOfWork _unitOfWork;

    public OrderStockReleaseService(
        IBusinessDbContext businessDbContext,
        IUnitOfWork unitOfWork)
    {
        _businessDbContext = businessDbContext;
        _unitOfWork = unitOfWork;
    }

    public Task<Result> ReleaseAsync(
        Order order,
        CancellationToken cancellationToken = default)
    {
        return ReleaseManyAsync([order], cancellationToken);
    }

    public async Task<Result> ReleaseManyAsync(
        IReadOnlyCollection<Order> orders,
        CancellationToken cancellationToken = default)
    {
        if (orders is null || orders.Count == 0)
            return Result.Failure(OrderErrors.NotFound);

        if (orders.Any(order =>
            order.Status != OrderStatus.PendingPayment ||
            order.StockReleased ||
            order.BranchId is null))
        {
            return Result.Failure(OrderErrors.InvalidStatus);
        }

        try
        {
            await _businessDbContext.ExecuteInSerializableTransactionAsync(
                async ct =>
                {
                    var restorations = new List<(
                        Order Order,
                        List<(OrderItem Item, BranchInventory Inventory)> Inventories,
                        List<OrderLotAllocation> Allocations,
                        Dictionary<Guid, InventoryLot> Lots)>();

                    // Validate every order's inventory and lot allocations before
                    // changing any order or stock record in this checkout.
                    foreach (var order in orders)
                    {
                        var inventories = new List<(OrderItem Item, BranchInventory Inventory)>();

                        foreach (var item in order.Items)
                        {
                            var inventory = await _businessDbContext.BranchInventories
                                .FirstOrDefaultAsync(
                                    x =>
                                        x.BranchId == order.BranchId &&
                                        x.ProductId == item.ProductId &&
                                        x.VariantId == item.VariantId,
                                    ct);

                            if (inventory is null)
                                throw new StockReleaseException(OrderErrors.NotFound);

                            inventories.Add((item, inventory));
                        }

                        var allocations = await _businessDbContext.OrderLotAllocations
                            .Where(x => x.OrderId == order.Id && x.RestoredAtUtc == null)
                            .ToListAsync(ct);

                        var allocatedLotIds = allocations
                            .Select(x => x.LotId)
                            .Distinct()
                            .ToArray();

                        var allocatedLots = await _businessDbContext.InventoryLots
                            .Where(x => allocatedLotIds.Contains(x.Id))
                            .ToDictionaryAsync(x => x.Id, ct);

                        if (allocatedLots.Count != allocatedLotIds.Length)
                            throw new StockReleaseException(OrderErrors.NotFound);

                        restorations.Add((order, inventories, allocations, allocatedLots));
                    }

                    foreach (var restoration in restorations)
                    {
                        var cancelResult = restoration.Order.Cancel();
                        if (cancelResult.IsFailure)
                            throw new StockReleaseException(cancelResult.Error);

                        foreach (var entry in restoration.Inventories)
                            entry.Inventory.IncreaseStock(entry.Item.Quantity);

                        var restoredAtUtc = DateTime.UtcNow;
                        foreach (var allocation in restoration.Allocations)
                        {
                            restoration.Lots[allocation.LotId].RestoreConsumedQuantity(
                                allocation.Quantity,
                                restoredAtUtc);
                            allocation.MarkRestored(restoredAtUtc);
                        }

                        var markReleasedResult = restoration.Order.MarkStockReleased();
                        if (markReleasedResult.IsFailure)
                            throw new StockReleaseException(markReleasedResult.Error);
                    }

                    await _unitOfWork.SaveChangesAsync(ct);
                },
                cancellationToken);
        }
        catch (StockReleaseException exception)
        {
            return Result.Failure(exception.Error);
        }

        return Result.Success();
    }

    private sealed class StockReleaseException : Exception
    {
        public StockReleaseException(Error error)
            : base(error.Description)
        {
            Error = error;
        }

        public Error Error { get; }
    }
}

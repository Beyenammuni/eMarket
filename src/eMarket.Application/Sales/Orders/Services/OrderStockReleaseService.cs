using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.Entities;
using eMarket.SharedKernel.Exceptions;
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

        // A checkout may be passed more than once by a retried caller.
        // Process each persisted order at most once within this invocation.
        var distinctOrders = orders
            .Where(order => order is not null)
            .DistinctBy(order => order.Id)
            .ToArray();

        if (distinctOrders.Length == 0)
            return Result.Failure(OrderErrors.NotFound);

        var orderIds = distinctOrders.Select(order => order.Id).ToArray();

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

                    // The caller can hold stale Order instances (for example,
                    // two expiration-worker scopes loaded the same order).
                    // Re-read the committed state inside the serializable
                    // transaction before touching inventory. RowVersion on
                    // Order is the final concurrency guard at SaveChanges.
                    foreach (var order in distinctOrders)
                    {
                        var persistedOrder = await _businessDbContext.Orders
                            .AsNoTracking()
                            .Where(x => x.Id == order.Id)
                            .Select(x => new
                            {
                                x.Status,
                                x.StockReleased,
                                x.BranchId
                            })
                            .SingleOrDefaultAsync(ct);

                        if (persistedOrder is null)
                            throw new StockReleaseException(OrderErrors.NotFound);

                        // A previous request/worker already completed this
                        // release. Treat the retry as successful and do not
                        // increment stock or restore FEFO allocations again.
                        if (persistedOrder.StockReleased)
                            continue;

                        if (persistedOrder.Status != OrderStatus.PendingPayment ||
                            persistedOrder.BranchId is null ||
                            order.BranchId is null)
                        {
                            throw new StockReleaseException(OrderErrors.InvalidStatus);
                        }

                        var inventories = new List<(OrderItem Item, BranchInventory Inventory)>();

                        foreach (var item in order.Items)
                        {
                            var inventory = await _businessDbContext.BranchInventories
                                .FirstOrDefaultAsync(
                                    x =>
                                        x.BranchId == persistedOrder.BranchId &&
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

                    if (restorations.Count > 0)
                        await _unitOfWork.SaveChangesAsync(ct);
                },
                cancellationToken);
        }
        catch (StockReleaseException exception)
        {
            return Result.Failure(exception.Error);
        }
        catch (ConcurrencyException)
        {
            // Another worker may have won the same release race. Only treat
            // the conflict as a successful retry if every requested order is
            // now durably marked as released; otherwise preserve the conflict.
            var allReleased = await _businessDbContext.Orders
                .AsNoTracking()
                .Where(order => orderIds.Contains(order.Id))
                .CountAsync(order => order.StockReleased, cancellationToken);

            if (allReleased == orderIds.Length)
                return Result.Success();

            throw;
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

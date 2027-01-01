
using eMarket.Application.Common.IRepositories;
using eMarket.Application.AI.Merchant;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Businesses;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class MerchantAnalyticsRepository(
    AppDbContext context) : IMerchantAnalyticsRepository
{
    private static readonly OrderStatus[] SalesStatuses =
    [
        OrderStatus.Paid,
        OrderStatus.Processing,
        OrderStatus.Shipped,
        OrderStatus.Delivered
    ];

    public async Task<IReadOnlyList<Guid>> GetCensoredProductsAsync(Guid businessId, Guid? branchId,
        DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        ValidatePeriod(fromUtc, toUtc);
        var lost = context.MerchantUnfulfilledDemandEvents.AsNoTracking()
            .Where(x => x.BusinessId == businessId && (!branchId.HasValue || x.BranchId == branchId) &&
                x.OccurredAtUtc >= fromUtc && x.OccurredAtUtc < toUtc &&
                x.Reason == "OutOfStock" && x.UnavailableUnits > 0).Select(x => x.ProductId);
        var unavailable = context.MerchantInventoryAvailabilityObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && (!branchId.HasValue || x.BranchId == branchId) &&
                x.CapturedAtUtc >= fromUtc && x.CapturedAtUtc < toUtc &&
                x.SellableUnits == 0).Select(x => x.ProductId);
        return await lost.Union(unavailable).ToListAsync(cancellationToken);
    }

    public async Task<MerchantSalesSummary> GetSalesSummaryAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(fromUtc, toUtc);

        var orders = GetSalesOrders(
            businessId, branchId, fromUtc, toUtc);

        var currency = await GetSingleCurrencyAsync(
            orders, cancellationToken);

        var items = orders.SelectMany(order => order.Items);

        var totalUnitsSold = await items.SumAsync(
            item => (int?)item.Quantity,
            cancellationToken) ?? 0;

        var totalRevenue = await items.SumAsync(
            item => (decimal?)(item.UnitPrice.Amount * item.Quantity),
            cancellationToken) ?? 0m;

        var totalDiscount = await items.SumAsync(
            item => (decimal?)(item.DiscountAmount.Amount * item.Quantity),
            cancellationToken) ?? 0m;

        var ordersCount = await orders.CountAsync(cancellationToken);

        return new MerchantSalesSummary(
            PaidOrdersCount: ordersCount,
            TotalUnitsSold: totalUnitsSold,
            TotalRevenue: totalRevenue,
            TotalDiscount: totalDiscount,
            Currency: currency ?? 0);
    }

    public async Task<IReadOnlyList<MerchantDailySales>> GetDailySalesAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(fromUtc, toUtc);

        var orders = GetSalesOrders(
            businessId, branchId, fromUtc, toUtc);

        await GetSingleCurrencyAsync(orders, cancellationToken);

        var dailySales = await orders
            .SelectMany(
                order => order.Items,
                (order, item) => new
                {
                    order.CreatedAt,
                    item.Quantity,
                    Revenue = item.UnitPrice.Amount * item.Quantity
                })
            .GroupBy(item => item.CreatedAt.Date)
            .Select(group => new
            {
                Date = group.Key,
                UnitsSold = group.Sum(item => item.Quantity),
                Revenue = group.Sum(item => item.Revenue)
            })
            .OrderBy(item => item.Date)
            .ToListAsync(cancellationToken);

        var dailyOrders = await orders
            .GroupBy(order => order.CreatedAt.Date)
            .Select(group => new
            {
                Date = group.Key,
                Count = group.Count()
            })
            .ToDictionaryAsync(
                item => item.Date,
                item => item.Count,
                cancellationToken);

        return dailySales
            .Select(day => new MerchantDailySales(
                day.Date,
                dailyOrders.GetValueOrDefault(day.Date),
                day.UnitsSold,
                day.Revenue))
            .ToList();
    }

    public async Task<IReadOnlyList<MerchantProductDailySales>> GetProductDailySalesAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(fromUtc, toUtc);

        var orders = GetSalesOrders(
            businessId, branchId, fromUtc, toUtc);

        var results = await orders
            .SelectMany(order => order.Items.Select(item => new
            {
                item.ProductId,
                item.ProductName,
                order.CreatedAt,
                item.Quantity
            }))
            .GroupBy(item => new
            {
                item.ProductId,
                item.ProductName,
                Date = item.CreatedAt.Date
            })
            .Select(group => new
            {
                ProductId = group.Key.ProductId,
                ProductName = group.Key.ProductName,
                Date = group.Key.Date,
                UnitsSold = group.Sum(item => item.Quantity)
            })
            .OrderBy(item => item.ProductId)
            .ThenBy(item => item.Date)
            .ToListAsync(cancellationToken);

        return results
            .Select(item => new MerchantProductDailySales(
                item.ProductId.Value,
                item.ProductName,
                item.Date,
                item.UnitsSold))
            .ToList();
    }

    public async Task<IReadOnlyList<MerchantTopProduct>> GetTopProductsAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        int take = 10,
        CancellationToken cancellationToken = default)
    {
        ValidatePeriod(fromUtc, toUtc);

        if (take is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(take));

        var orders = GetSalesOrders(
            businessId, branchId, fromUtc, toUtc);

        await GetSingleCurrencyAsync(orders, cancellationToken);

        var results = await orders
            .SelectMany(order => order.Items)
            .GroupBy(item => new
            {
                item.ProductId,
                item.ProductName
            })
            .Select(group => new
            {
                ProductId = group.Key.ProductId,
                ProductName = group.Key.ProductName,
                QuantitySold = group.Sum(item => item.Quantity),
                Revenue = group.Sum(
                    item => item.UnitPrice.Amount * item.Quantity)
            })
            .OrderByDescending(item => item.QuantitySold)
            .ThenByDescending(item => item.Revenue)
            .Take(take)
            .ToListAsync(cancellationToken);

        return results
            .Select(item => new MerchantTopProduct(
                item.ProductId.Value,
                item.ProductName,
                item.QuantitySold,
                item.Revenue))
            .ToList();
    }

    public async Task<IReadOnlyList<MerchantProductSignal>> GetProductSignalsAsync(
        Guid businessId,
        Guid? branchId,
        DateTime asOfUtc,
        CancellationToken cancellationToken = default)
    {
        if (businessId == Guid.Empty || asOfUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException(
                "Business and UTC timestamp are required.");

        var typedBusinessId = BusinessId.Create(businessId);

        BranchId? typedBranchId = branchId.HasValue
            ? BranchId.Create(branchId.Value)
            : null;

        if (typedBranchId is not null &&
            !await context.Branches.AnyAsync(
                x => x.Id == typedBranchId &&
                     x.BusinessId == typedBusinessId &&
                     x.IsActive,
                cancellationToken))
        {
            throw new MerchantBranchScopeException(
                "Branch does not belong to the requested business or is inactive.");
        }

        var products = await context.Products
            .AsNoTracking()
            .Where(x =>
                !x.IsDeleted &&
                x.Status == ProductStatus.Active &&
                x.BusinessId == typedBusinessId)
            .Select(x => new
            {
                x.Id,
                x.Name
            })
            .ToListAsync(cancellationToken);

        // Aggregate branch stock is a physical control total, not proof that stock
        // is sellable. Only verified, unblocked, unexpired lots count as available
        // for surplus decisions. The difference is surfaced as excluded stock.
        var inventoryQuery = context.BranchInventories
            .AsNoTracking()
            .Where(inventory =>
                context.Branches.Any(branch =>
                    branch.Id == inventory.BranchId &&
                    branch.BusinessId == typedBusinessId &&
                    branch.IsActive));

        var lotQuery = context.InventoryLots
            .AsNoTracking()
            .Where(lot =>
                context.Branches.Any(branch =>
                    branch.Id == lot.BranchId &&
                    branch.BusinessId == typedBusinessId &&
                    branch.IsActive) &&
                !lot.IsBlocked &&
                lot.StorageVerifiedAtUtc.HasValue &&
                lot.QuantityRemaining > lot.ReservedQuantity &&
                (!lot.ExpiryDate.HasValue || lot.ExpiryDate.Value >= DateOnly.FromDateTime(asOfUtc)));

        if (typedBranchId is not null)
        {
            inventoryQuery = inventoryQuery.Where(
                inventory => inventory.BranchId == typedBranchId);
            lotQuery = lotQuery.Where(lot => lot.BranchId == typedBranchId);
        }

        var inventoryRows = await inventoryQuery
            .Select(inventory => new
            {
                ProductId = inventory.ProductId.Value,
                AvailableQuantity = inventory.Quantity - inventory.ReservedQuantity
            })
            .ToListAsync(cancellationToken);

        var eligibleLotRows = await lotQuery
            .Select(lot => new
            {
                ProductId = lot.ProductId.Value,
                AvailableQuantity = lot.QuantityRemaining - lot.ReservedQuantity
            })
            .ToListAsync(cancellationToken);

        var aggregateStockByProduct = inventoryRows
            .GroupBy(item => item.ProductId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.AvailableQuantity));
        var eligibleLotStockByProduct = eligibleLotRows
            .GroupBy(item => item.ProductId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.AvailableQuantity));

        var start = asOfUtc.AddDays(-60);

        var sales = await GetSalesOrders(
                businessId,
                branchId,
                start,
                asOfUtc)
            .SelectMany(order => order.Items.Select(item => new
            {
                item.ProductId,
                item.Quantity,
                order.CreatedAt
            }))
            .ToListAsync(cancellationToken);

        var thirtyDaysAgo = asOfUtc.AddDays(-30);

        return products.Select(product =>
        {
            var recent = sales
                .Where(x =>
                    x.ProductId == product.Id &&
                    x.CreatedAt >= thirtyDaysAgo)
                .Sum(x => x.Quantity);

            var previous = sales
                .Where(x =>
                    x.ProductId == product.Id &&
                    x.CreatedAt < thirtyDaysAgo)
                .Sum(x => x.Quantity);

            var stockProjection = MerchantInventoryStockProjection.Calculate(
                aggregateStockByProduct.GetValueOrDefault(product.Id.Value),
                eligibleLotStockByProduct.GetValueOrDefault(product.Id.Value));

            return new MerchantProductSignal(
                product.Id.Value,
                product.Name.Value,
                stockProjection.AvailableStock,
                recent,
                previous,
                stockProjection.ExcludedUntrackedStockUnits,
                stockProjection.LotInventoryMismatchUnits);
        }).ToList();
    }

    private IQueryable<Order> GetSalesOrders(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc)
    {
        var typedBusinessId = BusinessId.Create(businessId);

        var query = context.Orders
            .AsNoTracking()
            .Where(order =>
                order.BusinessId == typedBusinessId &&
                SalesStatuses.Contains(order.Status) &&
                order.CreatedAt >= fromUtc &&
                order.CreatedAt < toUtc);

        if (branchId.HasValue)
        {
            var typedBranchId = BranchId.Create(branchId.Value);

            query = query.Where(order =>
                order.BranchId == typedBranchId);
        }

        return query;
    }

    private static async Task<int?> GetSingleCurrencyAsync(
        IQueryable<Order> orders,
        CancellationToken cancellationToken)
    {
        var currencies = await orders
            .SelectMany(order => order.Items)
            .Select(item => (int)item.UnitPrice.Currency)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        if (currencies.Count > 1)
        {
            throw new MerchantCurrencyAggregationException(
                "The report contains multiple currencies. " +
                "Sales must not be aggregated across different currencies.");
        }

        return currencies.Count == 1 ? currencies[0] : null;
    }

    private static void ValidatePeriod(
        DateTime fromUtc,
        DateTime toUtc)
    {
        if (fromUtc >= toUtc)
        {
            throw new ArgumentException(
                "The start date must be earlier than the end date.");
        }

        if (fromUtc.Kind != DateTimeKind.Utc ||
            toUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "Dates must be UTC.");
        }
    }
}

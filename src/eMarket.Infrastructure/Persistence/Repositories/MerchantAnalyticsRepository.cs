
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Catalog.Products;
using Microsoft.EntityFrameworkCore;
using eMarket.Domain.Businesses;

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

        var salesItems = orders.SelectMany(order => order.Items);

        var currencies = await salesItems
            .Select(item => (int)item.UnitPrice.Currency)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        if (currencies.Count > 1)
        {
            throw new InvalidOperationException(
                "The report contains multiple currencies. " +
                "Sales must not be aggregated across different currencies.");
        }

        var totalUnitsSold = await salesItems
            .SumAsync(item => (int?)item.Quantity, cancellationToken) ?? 0;

        var totalRevenue = await salesItems
            .SumAsync(
                item => (decimal?)(item.UnitPrice.Amount * item.Quantity),
                cancellationToken) ?? 0m;

        var totalDiscount = await salesItems
            .SumAsync(
                item => (decimal?)(item.DiscountAmount.Amount * item.Quantity),
                cancellationToken) ?? 0m;

        var ordersCount = await orders.CountAsync(cancellationToken);

        return new MerchantSalesSummary(
            PaidOrdersCount: ordersCount,
            TotalUnitsSold: totalUnitsSold,
            TotalRevenue: totalRevenue,
            TotalDiscount: totalDiscount,
            Currency: currencies.Count == 1 ? currencies[0] : 0);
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

        var salesItems = orders.SelectMany(
            order => order.Items,
            (order, item) => new
            {
                order.CreatedAt,
                Item = item
            });

        var currencies = await salesItems
            .Select(x => (int)x.Item.UnitPrice.Currency)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        if (currencies.Count > 1)
        {
            throw new InvalidOperationException(
                "The report contains multiple currencies. " +
                "Sales must not be aggregated across different currencies.");
        }

        var dailySales = await salesItems
            .GroupBy(x => x.CreatedAt.Date)
            .Select(group => new
            {
                Date = group.Key,
                UnitsSold = group.Sum(x => x.Item.Quantity),
                Revenue = group.Sum(
                    x => x.Item.UnitPrice.Amount * x.Item.Quantity)
            })
            .OrderBy(x => x.Date)
            .ToListAsync(cancellationToken);

        var dailyOrders = await orders
            .GroupBy(order => order.CreatedAt.Date)
            .Select(group => new
            {
                Date = group.Key,
                Count = group.Count()
            })
            .ToDictionaryAsync(
                x => x.Date,
                x => x.Count,
                cancellationToken);

        return dailySales
            .Select(day => new MerchantDailySales(
                day.Date,
                dailyOrders.GetValueOrDefault(day.Date),
                day.UnitsSold,
                day.Revenue))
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
        {
            throw new ArgumentOutOfRangeException(nameof(take));
        }

        var orders = GetSalesOrders(
            businessId, branchId, fromUtc, toUtc);

        var salesItems = orders.SelectMany(order => order.Items);

        var currencies = await salesItems
            .Select(item => (int)item.UnitPrice.Currency)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        if (currencies.Count > 1)
        {
            throw new InvalidOperationException(
                "The report contains multiple currencies. " +
                "Sales must not be aggregated across different currencies.");
        }

        var results = await salesItems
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
            throw new ArgumentException("Business and UTC timestamp are required.");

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
                x.Name,
                x.StockQuantity
            })
            .ToListAsync(cancellationToken);

        var inventoryByProduct = new Dictionary<Guid, int>();

        if (typedBranchId is not null)
        {
            var rows = await context.BranchInventories
                .AsNoTracking()
                .Where(x => x.BranchId == typedBranchId)
                .Select(x => new
                {
                    x.ProductId,
                    AvailableQuantity = x.Quantity - x.ReservedQuantity
                })
                .ToListAsync(cancellationToken);

            inventoryByProduct = rows
                .GroupBy(x => x.ProductId.Value)
                .ToDictionary(
                    group => group.Key,
                    group => group.Sum(x => x.AvailableQuantity));
        }

        var start = asOfUtc.AddDays(-60);

        var sales = await GetSalesOrders(
                businessId,
                branchId,
                start,
                asOfUtc)
            .SelectMany(o => o.Items.Select(i => new
            {
                i.ProductId,
                i.Quantity,
                o.CreatedAt
            }))
            .ToListAsync(cancellationToken);

        var thirtyDaysAgo = asOfUtc.AddDays(-30);

        return products.Select(p =>
        {
            var recent = sales
                .Where(x =>
                    x.ProductId == p.Id &&
                    x.CreatedAt >= thirtyDaysAgo)
                .Sum(x => x.Quantity);

            var previous = sales
                .Where(x =>
                    x.ProductId == p.Id &&
                    x.CreatedAt < thirtyDaysAgo)
                .Sum(x => x.Quantity);

            var stock = typedBranchId is not null
                ? inventoryByProduct.GetValueOrDefault(p.Id.Value)
                : p.StockQuantity;

            return new MerchantProductSignal(
                p.Id.Value,
                p.Name.Value,
                stock,
                recent,
                previous);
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

    private static IQueryable<SalesItemRow> GetSalesItems(
        IQueryable<Order> orders)
    {
        return orders
            .SelectMany(order => order.Items.Select(item =>
                new SalesItemRow(
                    order.CreatedAt,
                    item.ProductId.Value,
                    item.ProductName,
                    item.Quantity,
                    item.UnitPrice.Amount * item.Quantity,
                    item.DiscountAmount.Amount * item.Quantity,
                    (int)item.UnitPrice.Currency)));
    }

    private static async Task<int?> GetSingleCurrencyAsync(
        IQueryable<SalesItemRow> items,
        CancellationToken cancellationToken)
    {
        var currencies = await items
            .Select(item => item.Currency)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        if (currencies.Count > 1)
        {
            throw new InvalidOperationException(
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

    private sealed record SalesItemRow(
        DateTime CreatedAt,
        Guid ProductId,
        string ProductName,
        int Quantity,
        decimal Revenue,
        decimal Discount,
        int Currency);
}

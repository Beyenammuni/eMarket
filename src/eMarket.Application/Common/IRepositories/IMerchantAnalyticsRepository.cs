
namespace eMarket.Application.Common.IRepositories;

public interface IMerchantAnalyticsRepository
{
    Task<IReadOnlyList<Guid>> GetCensoredProductsAsync(Guid businessId, Guid? branchId,
        DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<MerchantSalesSummary> GetSalesSummaryAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MerchantDailySales>> GetDailySalesAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MerchantProductDailySales>> GetProductDailySalesAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MerchantTopProduct>> GetTopProductsAsync(
        Guid businessId,
        Guid? branchId,
        DateTime fromUtc,
        DateTime toUtc,
        int take = 10,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MerchantProductSignal>> GetProductSignalsAsync(Guid businessId, Guid? branchId, DateTime asOfUtc, CancellationToken cancellationToken = default);
}

public sealed record MerchantProductSignal(Guid ProductId, string ProductName, int AvailableStock, int UnitsLast30Days, int UnitsPrevious30Days, int ExcludedUntrackedStockUnits = 0, int LotInventoryMismatchUnits = 0);

public sealed class MerchantBranchScopeException(string message) : Exception(message)
{
}

public sealed class MerchantCurrencyAggregationException(string message) : Exception(message)
{
}

public sealed class MerchantAnalyticsDataException(string message) : Exception(message)
{
}

public sealed record MerchantSalesSummary(
    int PaidOrdersCount,
    int TotalUnitsSold,
    decimal TotalRevenue,
    decimal TotalDiscount,
    int Currency);

public sealed record MerchantDailySales(
    DateTime Date,
    int OrdersCount,
    int UnitsSold,
    decimal Revenue);

public sealed record MerchantProductDailySales(
    Guid ProductId,
    string ProductName,
    DateTime Date,
    int UnitsSold);

public sealed record MerchantTopProduct(
    Guid ProductId,
    string ProductName,
    int QuantitySold,
    decimal Revenue);

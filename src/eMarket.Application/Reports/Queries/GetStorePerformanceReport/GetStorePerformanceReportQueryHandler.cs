using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Reports.Queries.GetStorePerformanceReport;

public sealed class GetStorePerformanceReportQueryHandler
    : IRequestHandler<GetStorePerformanceReportQuery, Result<StorePerformanceReportResponse>>
{
    private readonly IReportsDbContext _dbContext;
    private readonly ISellerPlanFeatureService _featureService;

    public GetStorePerformanceReportQueryHandler(
        IReportsDbContext dbContext,
        ISellerPlanFeatureService featureService)
    {
        _dbContext = dbContext;
        _featureService = featureService;
    }

    public async Task<Result<StorePerformanceReportResponse>> Handle(
        GetStorePerformanceReportQuery request,
        CancellationToken cancellationToken)
    {
        if (request.BusinessId == Guid.Empty || request.FromUtc >= request.ToUtc)
        {
            return Result<StorePerformanceReportResponse>.Failure(
                new Error(
                    "Reports.InvalidDateRange",
                    "The business ID or date range is invalid."));
        }

        var hasFeature = await _featureService.HasFeatureAsync(
            request.BusinessId,
            SellerPlanFeatureCodes.Reports.StorePerformance,
            cancellationToken);

        if (!hasFeature)
        {
            return Result<StorePerformanceReportResponse>.Failure(
                new Error(
                    "Reports.ProFeatureRequired",
                    "This feature requires a PRO subscription."));
        }

        var businessOrders = await _dbContext.Orders
            .AsNoTracking()
            .Include(order => order.Items)
            .Where(order => order.BusinessId == BusinessId.Create(request.BusinessId))
            .ToListAsync(cancellationToken);

        if (businessOrders.Count == 0)
        {
            return Result<StorePerformanceReportResponse>.Success(
                new StorePerformanceReportResponse(0m, 0m, 0m, 0m, 0, 0));
        }

        var checkoutIds = businessOrders
            .Select(order => order.CheckoutId ?? order.Id.Value)
            .Distinct()
            .ToList();

        var standaloneOrderIds = checkoutIds
            .Select(OrderId.Create)
            .ToArray();

        var checkoutOrderReferences = await _dbContext.Orders
            .AsNoTracking()
            .Where(order =>
                (order.CheckoutId.HasValue && checkoutIds.Contains(order.CheckoutId.Value)) ||
                (!order.CheckoutId.HasValue && standaloneOrderIds.Contains(order.Id)))
            .OrderBy(order => order.Id)
            .Select(order => new { order.Id, order.CheckoutId })
            .ToListAsync(cancellationToken);

        var checkoutOrderKeys = checkoutOrderReferences
            .Select(order => new
            {
                OrderId = order.Id.Value,
                CheckoutId = order.CheckoutId ?? order.Id.Value
            })
            .ToList();

        var primaryOrderIdsByCheckout = checkoutOrderKeys
            .GroupBy(order => order.CheckoutId)
            .ToDictionary(group => group.Key, group => group.First().OrderId);

        var primaryOrderIds = primaryOrderIdsByCheckout.Values.Distinct().ToList();

        var payments = await _dbContext.Payments
            .AsNoTracking()
            .Where(payment =>
                payment.Status == PaymentStatus.Succeeded &&
                payment.OrderId.HasValue &&
                primaryOrderIds.Contains(payment.OrderId.Value) &&
                (payment.UpdatedAt ?? payment.CreatedAt) >= request.FromUtc &&
                (payment.UpdatedAt ?? payment.CreatedAt) < request.ToUtc)
            .Select(payment => new
            {
                PaymentId = payment.Id.Value,
                OrderId = payment.OrderId!.Value,
                Amount = payment.Amount.Amount,
                Commission = payment.PlatformCommissionAmount.Amount
            })
            .ToListAsync(cancellationToken);

        var paymentIds = payments.Select(payment => payment.PaymentId).ToList();
        var storeCommissionByPayment = await _dbContext.PlatformRevenueLedgerEntries
            .AsNoTracking()
            .Where(entry =>
                entry.SourceType == "Payment" &&
                entry.Kind == PlatformRevenueEntryKind.Recognition &&
                entry.BusinessId == request.BusinessId &&
                paymentIds.Contains(entry.SourceId))
            .ToDictionaryAsync(entry => entry.SourceId, entry => entry.PlatformRevenueAmount, cancellationToken);

        var checkoutOrderCounts = checkoutOrderKeys
            .GroupBy(order => order.CheckoutId)
            .ToDictionary(group => group.Key, group => group.Count());

        var paymentsByPrimaryOrder = payments.ToDictionary(payment => payment.OrderId);
        var paidOrders = new List<(Order Order, Guid PaymentOrderId, decimal Commission)>();

        foreach (var order in businessOrders)
        {
            var checkoutId = order.CheckoutId ?? order.Id.Value;
            if (!primaryOrderIdsByCheckout.TryGetValue(checkoutId, out var primaryOrderId) ||
                !paymentsByPrimaryOrder.TryGetValue(primaryOrderId, out var payment))
            {
                continue;
            }

            var commission = storeCommissionByPayment.TryGetValue(
                payment.PaymentId,
                out var storeCommission)
                ? storeCommission
                : checkoutOrderCounts.GetValueOrDefault(checkoutId) == 1
                    ? payment.Commission
                    : 0m;

            paidOrders.Add((order, primaryOrderId, commission));
        }

        var totalSales = paidOrders.Sum(x => x.Order.TotalAmount);
        var totalCommission = paidOrders.Sum(x => x.Commission);
        var paidOrdersCount = paidOrders.Select(x => x.Order.Id.Value).Distinct().Count();
        var totalProductsSold = paidOrders.Sum(x => x.Order.Items.Sum(item => item.Quantity));

        var response = new StorePerformanceReportResponse(
            totalSales,
            totalCommission,
            totalSales - totalCommission,
            paidOrdersCount == 0 ? 0m : totalSales / paidOrdersCount,
            paidOrdersCount,
            totalProductsSold);

        return Result<StorePerformanceReportResponse>.Success(response);
    }
}

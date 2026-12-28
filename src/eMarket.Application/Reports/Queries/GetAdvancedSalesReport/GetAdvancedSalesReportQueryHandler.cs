using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Reports.Queries.GetAdvancedSalesReport;

internal sealed class GetAdvancedSalesReportQueryHandler
    : IRequestHandler<GetAdvancedSalesReportQuery, Result<AdvancedSalesReportResponse>>
{
    private readonly IReportsDbContext _dbContext;
    private readonly ISellerPlanFeatureService _featureService;

    public GetAdvancedSalesReportQueryHandler(
        IReportsDbContext dbContext,
        ISellerPlanFeatureService featureService)
    {
        _dbContext = dbContext;
        _featureService = featureService;
    }

    public async Task<Result<AdvancedSalesReportResponse>> Handle(
        GetAdvancedSalesReportQuery request,
        CancellationToken cancellationToken)
    {
        if (request.BusinessId == Guid.Empty)
        {
            return Result<AdvancedSalesReportResponse>.Failure(
                new Error("Reports.InvalidBusinessId", "Business ID is required."));
        }

        if (request.FromUtc >= request.ToUtc)
        {
            return Result<AdvancedSalesReportResponse>.Failure(
                new Error("Reports.InvalidDateRange", "The start date must be earlier than the end date."));
        }

        var hasFeature = await _featureService.HasFeatureAsync(
            request.BusinessId,
            SellerPlanFeatureCodes.Reports.AdvancedSales,
            cancellationToken);

        if (!hasFeature)
        {
            return Result<AdvancedSalesReportResponse>.Failure(
                new Error(
                    "Reports.ProFeatureRequired",
                    "Advanced sales reports require an active PRO subscription."));
        }

        var businessOrders = await _dbContext.Orders
            .AsNoTracking()
            .Include(order => order.Items)
            .Where(order => order.BusinessId == BusinessId.Create(request.BusinessId))
            .ToListAsync(cancellationToken);

        if (businessOrders.Count == 0)
        {
            return Result<AdvancedSalesReportResponse>.Success(
                new AdvancedSalesReportResponse(
                    0m, 0m, 0m, 0, 0,
                    Array.Empty<DailySalesReportItem>()));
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
                SalesDate = (payment.UpdatedAt ?? payment.CreatedAt).Date,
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
        var paidOrders = new List<(Order Order, DateTime SalesDate, Guid PaymentOrderId, decimal Commission)>();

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

            paidOrders.Add((order, payment.SalesDate, primaryOrderId, commission));
        }

        var dailySales = paidOrders
            .GroupBy(order => order.SalesDate.Date)
            .OrderBy(group => group.Key)
            .Select(group => new DailySalesReportItem(
                group.Key,
                group.Sum(x => x.Order.TotalAmount),
                group.Sum(x => x.Commission),
                group.Sum(x => x.Order.TotalAmount - x.Commission),
                group.Select(x => x.Order.Id.Value).Distinct().Count()))
            .ToList();

        var totalSales = paidOrders.Sum(x => x.Order.TotalAmount);
        var totalCommission = paidOrders.Sum(x => x.Commission);
        var totalSellerNet = totalSales - totalCommission;

        var response = new AdvancedSalesReportResponse(
            totalSales,
            totalCommission,
            totalSellerNet,
            paidOrders.Select(x => x.Order.Id.Value).Distinct().Count(),
            paidOrders.Select(x => x.PaymentOrderId).Distinct().Count(),
            dailySales);

        return Result<AdvancedSalesReportResponse>.Success(response);
    }
}

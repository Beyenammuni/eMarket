using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Procurement;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.AI.DecisionEngine;

public sealed class MerchantReplenishmentPlanningService(
    IBusinessDbContext db,
    ICurrentUser currentUser,
    IBusinessAuthorization authorization)
{
    private static readonly OrderStatus[] DemandStatuses =
    [
        OrderStatus.Paid, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered
    ];

    public async Task<MerchantReplenishmentPlan> PlanAsync(
        Guid businessId,
        Guid branchId,
        int serviceLevelPercent = 95,
        int lookbackDays = 28,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedAccessException("Authentication is required.");
        if (businessId == Guid.Empty)
            throw new ArgumentException("A valid business ID is required.", nameof(businessId));
        if (branchId == Guid.Empty)
            throw new ArgumentException("A valid branch ID is required.", nameof(branchId));
        if (lookbackDays is < 14 or > 90)
            throw new ArgumentOutOfRangeException(nameof(lookbackDays), "Lookback must be between 14 and 90 complete calendar days.");
        if (serviceLevelPercent is not (90 or 95 or 97 or 99))
            throw new ArgumentOutOfRangeException(nameof(serviceLevelPercent), "Choose a supported service level: 90, 95, 97 or 99.");

        var scopedBusinessId = BusinessId.Create(businessId);
        if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, cancellationToken))
            throw new UnauthorizedAccessException("You do not have permission to manage stock for this business.");

        var scopedBranchId = BranchId.Create(branchId);
        var branches = await db.Branches.AsNoTracking()
            .Where(x => x.BusinessId == scopedBusinessId && x.Id == scopedBranchId && x.IsActive)
            .Select(x => new { Id = x.Id.Value, x.Name })
            .ToListAsync(cancellationToken);
        if (branches.Count == 0)
            throw new KeyNotFoundException("The selected branch is inactive or does not belong to this business.");

        var branchNames = branches.ToDictionary(x => x.Id, x => x.Name);
        var asOfUtc = DateTime.UtcNow;
        var asOfDate = DateOnly.FromDateTime(asOfUtc);
        var periodStartDate = asOfDate.AddDays(-lookbackDays);
        var periodStartUtc = periodStartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var periodEndUtc = asOfDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var salesRows = await db.Orders.AsNoTracking()
            .Where(x => x.BusinessId == scopedBusinessId &&
                x.BranchId == scopedBranchId &&
                DemandStatuses.Contains(x.Status) &&
                x.CreatedAt >= periodStartUtc && x.CreatedAt < periodEndUtc)
            .SelectMany(order => order.Items.Select(item => new
            {
                ProductId = item.ProductId.Value,
                BranchId = order.BranchId!.Value,
                SoldAtUtc = order.CreatedAt,
                item.Quantity
            }))
            .ToListAsync(cancellationToken);

        var lots = await db.InventoryLots.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId)
            .Select(x => new
            {
                ProductId = x.ProductId.Value,
                BranchId = x.BranchId.Value,
                x.AvailableQuantity,
                x.ExpiryDate,
                x.StorageVerifiedAtUtc,
                x.IsBlocked
            })
            .ToListAsync(cancellationToken);

        var inventoryRows = await db.BranchInventories.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId)
            .Select(x => new
            {
                ProductId = x.ProductId.Value,
                BranchId = x.BranchId.Value,
                AvailableUnits = x.Quantity - x.ReservedQuantity
            })
            .ToListAsync(cancellationToken);

        var inboundRows = await db.SupplierPurchaseOrders.AsNoTracking()
            .Where(x => x.BuyerBusinessId == scopedBusinessId &&
                x.DestinationBranchId == scopedBranchId &&
                (x.Status == SupplierPurchaseOrderStatus.Submitted ||
                 x.Status == SupplierPurchaseOrderStatus.Accepted ||
                 x.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                x.OrderedUnits > x.ReceivedUnits)
            .Select(x => new
            {
                ProductId = x.ProductId.Value,
                BranchId = x.DestinationBranchId.Value,
                OutstandingUnits = x.OrderedUnits - x.ReceivedUnits
            })
            .ToListAsync(cancellationToken);

        var productIdValues = salesRows.Select(x => x.ProductId)
            .Concat(lots.Select(x => x.ProductId))
            .Concat(inboundRows.Select(x => x.ProductId))
            .Concat(inventoryRows.Select(x => x.ProductId))
            .Distinct().ToArray();
        if (productIdValues.Length == 0)
            return new MerchantReplenishmentPlan(businessId, asOfUtc, lookbackDays,
                serviceLevelPercent, []);

        var productIds = productIdValues.Select(ProductId.Create).ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(x => productIds.Contains(x.Id) && !x.IsDeleted && x.Status == ProductStatus.Active)
            .ToListAsync(cancellationToken);
        var productById = products.ToDictionary(x => x.Id.Value, x => new
        {
            ProductName = x.Name.Value,
            Currency = x.Price.Currency.ToString()
        });

        var offers = await (
            from offer in db.ProducerSupplyOffers.AsNoTracking()
            join supplier in db.Businesses.AsNoTracking()
                on offer.ProducerBusinessId equals supplier.Id
            where productIds.Contains(offer.ProductId) &&
                offer.IsVerified &&
                offer.AvailableUnits > 0 &&
                supplier.IsApproved &&
                supplier.Status == BusinessStatus.Active
            select new
            {
                ProductId = offer.ProductId.Value,
                SupplierBusinessId = offer.ProducerBusinessId.Value,
                SupplyOfferId = offer.Id,
                offer.AvailableUnits,
                offer.UnitPrice,
                offer.Currency,
                offer.LeadTimeDays,
                offer.MinimumOrderQuantity,
                offer.OrderMultipleUnits,
                offer.IsLocal
            })
            .ToListAsync(cancellationToken);

        var salesByKeyAndDate = salesRows
            .GroupBy(x => (x.ProductId, x.BranchId, Date: DateOnly.FromDateTime(x.SoldAtUtc)))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.Quantity));
        var eligibleLotStockByKey = lots
            .Where(x => !x.IsBlocked && x.StorageVerifiedAtUtc.HasValue &&
                x.AvailableQuantity > 0 && (!x.ExpiryDate.HasValue || x.ExpiryDate.Value >= asOfDate))
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.AvailableQuantity));
        var inboundByKey = inboundRows
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.OutstandingUnits));
        var aggregateStockByKey = inventoryRows
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.AvailableUnits));
        var totalLotStockByKey = lots
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.AvailableQuantity));

        var keys = salesRows.Select(x => (x.ProductId, x.BranchId))
            .Concat(lots.Select(x => (x.ProductId, x.BranchId)))
            .Concat(inboundRows.Select(x => (x.ProductId, x.BranchId)))
            .Concat(inventoryRows.Select(x => (x.ProductId, x.BranchId)))
            .Distinct()
            .Where(x => productById.ContainsKey(x.ProductId))
            .OrderBy(x => x.BranchId).ThenBy(x => x.ProductId);

        var recommendations = new List<MerchantProductReplenishment>();
        foreach (var key in keys)
        {
            var product = productById[key.ProductId];
            var samples = Enumerable.Range(0, lookbackDays)
                .Select(offset =>
                {
                    var date = periodStartDate.AddDays(offset);
                    return new ReplenishmentDemandSample(date,
                        salesByKeyAndDate.GetValueOrDefault((key.ProductId, key.BranchId, date)));
                }).ToArray();

            var eligibleLotStock = eligibleLotStockByKey.GetValueOrDefault(key);
            var aggregateAvailableStock = aggregateStockByKey.GetValueOrDefault(key);
            var eligibleOnHand = Math.Min(eligibleLotStock, aggregateAvailableStock);
            var hasObservedSales = samples.Any(x => x.UnitsSold > 0);
            MerchantSupplierReplenishmentScenario[] supplierScenarios = daysWithSales >= 6
                ? offers
                    .Where(x => x.ProductId == key.ProductId &&
                        x.Currency.Equals(product.Currency, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x.LeadTimeDays).ThenBy(x => x.UnitPrice)
                    .ThenBy(x => x.SupplierBusinessId)
                    .Select(offer => new MerchantSupplierReplenishmentScenario(
                        offer.SupplierBusinessId, offer.SupplyOfferId, offer.IsLocal, offer.UnitPrice, offer.Currency,
                        MerchantReplenishmentCalculator.Calculate(
                            samples, serviceLevelPercent, offer.LeadTimeDays,
                            eligibleOnHand,
                            inboundByKey.GetValueOrDefault(key),
                            offer.AvailableUnits,
                            offer.MinimumOrderQuantity, offer.OrderMultipleUnits)))
                    .ToArray()
                : [];

            var daysWithSales = samples.Count(x => x.UnitsSold > 0);
            var warnings = new List<string>
            {
                "Demand and inventory are aggregated at ProductId level; distinct product variants are not forecast separately.",
                "Returns and post-sale adjustments are not currently deducted from historical unit demand.",
                "Days without recorded orders are treated as zero sales; missing sales feeds and stockout-censored demand cannot be distinguished from true zero demand.",
                "Verified supplier offers do not declare branch delivery coverage; confirm that each supplier can serve this branch before ordering."
            };
            if (inboundByKey.GetValueOrDefault(key) > 0)
                warnings.Add("Submitted, accepted, and partially received inbound units are counted without a verified expected-arrival date; supplier acceptance and arrival before the planning horizon are not guaranteed.");
            if (daysWithSales is > 0 and < 6)
                warnings.Add($"Sales were observed on only {daysWithSales} of {lookbackDays} days; supplier order scenarios are withheld until at least 6 selling days are observed. This is a minimum data gate, not forecast calibration.");
            if (!hasObservedSales)
                warnings.Add("No sales were recorded in the selected complete-day window; supplier recommendations were withheld because zero demand is not proof of zero future demand.");
            else if (supplierScenarios.Length == 0)
                warnings.Add("No verified supplier offer in the product currency is available; a lead-time-based reorder point cannot be calculated.");
            if (lots.Any(x => x.ProductId == key.ProductId && x.BranchId == key.BranchId &&
                (x.IsBlocked || !x.StorageVerifiedAtUtc.HasValue ||
                 x.ExpiryDate.HasValue && x.ExpiryDate.Value < asOfDate)))
                warnings.Add("Some stock was excluded because it is blocked, unverified, or expired.");
            if (aggregateAvailableStock > totalLotStockByKey.GetValueOrDefault(key))
                warnings.Add("Aggregate branch inventory exceeds lot-tracked stock; untracked units are excluded from the eligible inventory position.");
            if (totalLotStockByKey.GetValueOrDefault(key) > aggregateAvailableStock)
                warnings.Add("Lot-tracked quantities exceed aggregate available branch stock; eligible lot stock was capped to the aggregate to avoid overstatement.");
            warnings.Add("The normal-demand safety-stock approximation is advisory and has not been calibrated by historical service-level backtesting.");

            recommendations.Add(new MerchantProductReplenishment(
                key.ProductId, product.ProductName, key.BranchId, branchNames[key.BranchId],
                samples.Length, daysWithSales,
                eligibleOnHand, inboundByKey.GetValueOrDefault(key),
                supplierScenarios, warnings));
        }

        return new MerchantReplenishmentPlan(businessId, asOfUtc, lookbackDays,
            serviceLevelPercent, recommendations);
    }
}

public sealed record MerchantReplenishmentPlan(
    Guid BusinessId, DateTime GeneratedAtUtc, int LookbackDays, int ServiceLevelPercent,
    IReadOnlyList<MerchantProductReplenishment> Products);

public sealed record MerchantProductReplenishment(
    Guid ProductId, string ProductName, Guid BranchId, string BranchName,
    int ObservedDays, int DaysWithSales, int EligibleOnHandUnits, int AcceptedInboundUnits,
    IReadOnlyList<MerchantSupplierReplenishmentScenario> SupplierScenarios,
    IReadOnlyList<string> Warnings);

public sealed record MerchantSupplierReplenishmentScenario(
    Guid SupplierBusinessId, Guid SupplyOfferId, bool IsLocal, decimal UnitPrice, string Currency,
    LeadTimeReplenishmentResult Calculation);

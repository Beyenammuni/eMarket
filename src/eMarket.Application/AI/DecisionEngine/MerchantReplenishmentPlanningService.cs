using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.IRepositories;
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

        var orderSalesRows = await db.Orders.AsNoTracking()
            .Where(x => x.BusinessId == scopedBusinessId &&
                x.BranchId == scopedBranchId &&
                DemandStatuses.Contains(x.Status) &&
                x.CreatedAt >= periodStartUtc && x.CreatedAt < periodEndUtc)
            .SelectMany(order => order.Items.Select(item => new
            {
                ProductId = item.ProductId.Value,
                BranchId = order.BranchId!.Value,
                SoldAtUtc = order.CreatedAt,
                Quantity = item.Quantity
            }))
            .ToListAsync(cancellationToken);

        // Imported product/variant observations take precedence over order-derived
        // aggregates for that product. Never merge the two sources: that would double count.
        var importedDailyObservations = await db.MerchantDailySalesObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.BusinessDate >= periodStartDate && x.BusinessDate < asOfDate)
            .Select(x => new
            {
                ProductId = x.ProductId,
                VariantId = x.VariantId,
                BranchId = x.BranchId,
                x.BusinessDate,
                x.UnitsSold,
                x.ReturnedUnits,
                x.IsComplete,
                x.CloseoutId
            })
            .ToListAsync(cancellationToken);

        var observedProductIds = importedDailyObservations
            .Select(x => x.ProductId).Distinct().ToHashSet();

        var trustedProductDailyRows = await db.MerchantDailySalesObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId == null && x.BusinessDate >= periodStartDate &&
                x.BusinessDate < asOfDate && x.IsComplete && x.CloseoutId != null &&
                db.MerchantDailyCloseouts.Any(closeout =>
                    closeout.Id == x.CloseoutId && closeout.BusinessId == businessId &&
                    closeout.BranchId == branchId && closeout.BusinessDate == x.BusinessDate &&
                    closeout.ReconciliationStatus == "Reconciled"))
            .Select(x => new
            {
                ProductId = x.ProductId,
                BranchId = x.BranchId,
                x.BusinessDate,
                x.UnitsSold,
                x.ReturnedUnits
            })
            .ToListAsync(cancellationToken);

        var trustedDailySalesRows = trustedProductDailyRows.Select(x => new
        {
            ProductId = x.ProductId,
            BranchId = x.BranchId,
            SoldAtUtc = x.BusinessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Quantity = x.UnitsSold
        });

        var salesRows = orderSalesRows
            .Where(x => !observedProductIds.Contains(x.ProductId))
            .Concat(trustedDailySalesRows)
            .ToList();

        var completeProductObservationIds = trustedProductDailyRows
            .GroupBy(x => x.ProductId)
            .Where(group => group.Select(x => x.BusinessDate).Distinct().Count() == lookbackDays)
            .Select(group => group.Key)
            .ToHashSet();

        // These are directly observed unavailable units, not estimated latent demand.
        // Absence of an event is never interpreted as zero lost demand.
        var confirmedUnfulfilledRows = await db.MerchantUnfulfilledDemandEvents.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId == null && x.Reason == "OutOfStock" &&
                x.OccurredAtUtc >= periodStartUtc && x.OccurredAtUtc < periodEndUtc &&
                x.UnavailableUnits > 0)
            .Select(x => new
            {
                ProductId = x.ProductId,
                BranchId = x.BranchId,
                x.OccurredAtUtc,
                x.UnavailableUnits
            })
            .ToListAsync(cancellationToken);
        var productsWithUnvalidatedStockoutDemand = confirmedUnfulfilledRows
            .Select(x => x.ProductId).ToHashSet();

        // A zero-sellable snapshot is evidence of a possible censored-sales period.
        // Reconstruct only sampled intervals; never infer continuous stockout between
        // widely spaced snapshots or fabricate latent demand from availability alone.
        var availabilitySamples = await db.MerchantInventoryAvailabilityObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId == null && x.CapturedAtUtc >= periodStartUtc &&
                x.CapturedAtUtc < periodEndUtc)
            .Select(x => new
            {
                x.ProductId,
                x.CapturedAtUtc,
                x.SellableUnits
            })
            .ToListAsync(cancellationToken);
        var sampledStockoutIntervals = MerchantStockoutIntervalReconstructor.Reconstruct(
            availabilitySamples.Select(x => new MerchantAvailabilitySample(
                x.ProductId,
                null,
                DateTime.SpecifyKind(x.CapturedAtUtc, DateTimeKind.Utc),
                x.SellableUnits)).ToArray(),
            DateTime.SpecifyKind(asOfUtc, DateTimeKind.Utc),
            TimeSpan.FromHours(24));
        var productsWithSampledStockout = sampledStockoutIntervals
            .Select(x => x.ProductId)
            .ToHashSet();
        productsWithUnvalidatedStockoutDemand.UnionWith(productsWithSampledStockout);

        var lots = await db.InventoryLots.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId && x.VariantId == null)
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
            .Where(x => x.BranchId == scopedBranchId && x.VariantId == null)
            .Select(x => new
            {
                ProductId = x.ProductId.Value,
                BranchId = x.BranchId.Value,
                AvailableUnits = x.Quantity - x.ReservedQuantity
            })
            .ToListAsync(cancellationToken);

        var inboundRows = await db.SupplierPurchaseOrders.AsNoTracking()
            .Where(x => x.BuyerBusinessId == scopedBusinessId &&
                x.DestinationBranchId == scopedBranchId && x.VariantId == null &&
                (x.Status == SupplierPurchaseOrderStatus.Accepted ||
                 x.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                x.OrderedUnits > x.ReceivedUnits)
            .Select(x => new
            {
                ProductId = x.ProductId.Value,
                BranchId = x.DestinationBranchId.Value,
                OutstandingUnits = x.OrderedUnits - x.ReceivedUnits,
                PlannedArrivalAtUtc = x.SupplierCommittedArrivalAtUtc ?? x.ExpectedArrivalAtUtc,
                HasSupplierCommittedEta = x.SupplierCommittedArrivalAtUtc.HasValue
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
            where productIds.Contains(offer.ProductId) && offer.VariantId == null &&
                offer.IsVerified &&
                offer.AvailableUnits > 0 &&
                supplier.IsApproved &&
                supplier.Status == BusinessStatus.Active &&
                db.ProducerSupplyOfferBranchCoverages.Any(coverage =>
                    coverage.SupplyOfferId == offer.Id &&
                    coverage.BranchId == scopedBranchId && coverage.IsActive)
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

        var backtestFacts = salesRows
            .Where(x => productById.ContainsKey(x.ProductId) &&
                completeProductObservationIds.Contains(x.ProductId))
            .GroupBy(x => x.ProductId)
            .OrderByDescending(group => group.Sum(row => row.Quantity))
            .Take(100)
            .SelectMany(group => group
                .GroupBy(row => DateTime.SpecifyKind(row.SoldAtUtc.Date, DateTimeKind.Utc))
                .Select(day => new MerchantProductDailySales(
                    group.Key,
                    productById[group.Key].ProductName,
                    day.Key,
                    day.Sum(row => row.Quantity))))
            .ToArray();
        var backtest = MerchantDemandBacktestEvaluator.Evaluate(
            backtestFacts, periodStartUtc, periodEndUtc,
            trainingDays: 7, horizonDays: 7, stepDays: 7);
        var backtestByProduct = backtest.Products.ToDictionary(item => item.ProductId);
        var forecastValidationByProduct = salesRows
            .Select(x => x.ProductId).Distinct()
            .ToDictionary(productId => productId, productId =>
            {
                var validation = backtestByProduct.TryGetValue(productId, out var result)
                    ? MerchantForecastCalibrationGate.Evaluate(
                        result, completeProductObservationIds.Contains(productId))
                    : MerchantForecastCalibrationGate.Evaluate(
                        (MerchantProductDemandBacktestResult?)null,
                        completeProductObservationIds.Contains(productId));

                // The current evaluator scores observed sales, not a fully validated
                // stockout-corrected demand target. Keep purchase-order execution locked.
                return productsWithUnvalidatedStockoutDemand.Contains(productId)
                    ? validation with
                    {
                        CanCreatePurchaseOrder = false,
                        Status = "StockoutCensoredDemandNotValidated"
                    }
                    : validation;
            });

        var salesByKeyAndDate = salesRows
            .GroupBy(x => (x.ProductId, x.BranchId, Date: DateOnly.FromDateTime(x.SoldAtUtc)))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.Quantity));
        var confirmedUnfulfilledByKeyAndDate = confirmedUnfulfilledRows
            .GroupBy(x => (x.ProductId, x.BranchId, Date: DateOnly.FromDateTime(x.OccurredAtUtc)))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.UnavailableUnits));
        var eligibleLotStockByKey = lots
            .Where(x => !x.IsBlocked && x.StorageVerifiedAtUtc.HasValue &&
                x.AvailableQuantity > 0 && (!x.ExpiryDate.HasValue || x.ExpiryDate.Value >= asOfDate))
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.AvailableQuantity));
        var inboundByKey = inboundRows
            .Where(x => x.PlannedArrivalAtUtc > asOfUtc)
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
                    if (!salesByKeyAndDate.TryGetValue((key.ProductId, key.BranchId, date), out var units))
                        return new ReplenishmentDemandSample(date, null);

                    var confirmedLostUnits = confirmedUnfulfilledByKeyAndDate
                        .GetValueOrDefault((key.ProductId, key.BranchId, date));
                    return new ReplenishmentDemandSample(date, checked(units + confirmedLostUnits));
                }).ToArray();

            var eligibleLotStock = eligibleLotStockByKey.GetValueOrDefault(key);
            var aggregateAvailableStock = aggregateStockByKey.GetValueOrDefault(key);
            var eligibleOnHand = Math.Min(eligibleLotStock, aggregateAvailableStock);
            var observedDays = samples.Count(x => x.UnitsSold.HasValue);
            var missingDays = samples.Length - observedDays;
            var completeDailyHistory = missingDays == 0;
            var daysWithSales = samples.Count(x => x.UnitsSold.GetValueOrDefault() > 0);
            var recentAverageDailyDemand = completeDailyHistory
                ? samples.TakeLast(7).Average(x => (decimal)x.UnitsSold!.Value)
                : (decimal?)null;
            var hasObservedSales = daysWithSales > 0;
            MerchantSupplierReplenishmentScenario[] supplierScenarios = completeDailyHistory && daysWithSales >= 6
            var hasObservedSales = samples.Any(x => x.UnitsSold > 0);
            MerchantSupplierReplenishmentScenario[] supplierScenarios = hasObservedSales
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
                            inboundRows.Where(inbound =>
                                inbound.ProductId == key.ProductId &&
                                inbound.BranchId == key.BranchId &&
                                inbound.PlannedArrivalAtUtc > asOfUtc &&
                                inbound.PlannedArrivalAtUtc <= asOfUtc.AddDays(offer.LeadTimeDays))
                                .Sum(inbound => inbound.OutstandingUnits),
                            offer.AvailableUnits,
                            offer.MinimumOrderQuantity, offer.OrderMultipleUnits,
                            recentAverageDailyDemand)))
                    .ToArray()
                : [];

            var forecastValidation = forecastValidationByProduct.GetValueOrDefault(key.ProductId)
                ?? new MerchantProductForecastValidation(0, null, null, null, null, false,
                    hasObservedSales ? "OutsideBacktestScope" : "NoBacktestSales");
            var hasVariantObservations = importedDailyObservations.Any(x =>
                x.ProductId == key.ProductId && x.VariantId.HasValue);
            var hasProductLevelObservations = importedDailyObservations.Any(x =>
                x.ProductId == key.ProductId && !x.VariantId.HasValue);
            var confirmedLostUnitsForProduct = confirmedUnfulfilledByKeyAndDate
                .Where(x => x.Key.ProductId == key.ProductId && x.Key.BranchId == key.BranchId)
                .Sum(x => x.Value);
            var warnings = new List<string>
            {
                "Only supplier offers with explicit active coverage for this branch are eligible. Supplier IsLocal status alone is not used to infer serviceability."
            };
            if (!hasProductLevelObservations && hasVariantObservations)
                warnings.Add("Variant-level sales evidence exists, but this replenishment workflow is still product-level; variant demand is not silently aggregated or used to create a product-level order.");
            if (!hasProductLevelObservations)
                warnings.Add("This product is still using legacy order-derived sales or has no product-level observation feed. Such rows do not prove complete daily coverage; returns and post-sale adjustments are not reconciled in this legacy path.");
            else
                warnings.Add("Demand uses gross fulfilled units; returns are recorded separately and do not erase the original customer demand. Returned stock is not added back to sellable inventory unless inventory movements record its disposition.");
            if (productsWithSampledStockout.Contains(key.ProductId))
                warnings.Add("Zero-sellable inventory snapshots indicate possible stockout-censored sales. Only sampled intervals are identified; no continuous outage duration or latent demand is inferred.");
            else
                warnings.Add("No product-level zero-sellable availability samples were found in this window. Sparse snapshots cannot prove continuous availability.");
            if (confirmedLostUnitsForProduct > 0)
                warnings.Add("Explicitly recorded unavailable demand events are included as observed lost units; sampled availability intervals are used only as a conservative forecast safety gate.");
            if (hasProductLevelObservations && !completeProductObservationIds.Contains(key.ProductId))
                warnings.Add("Imported product-level sales observations do not cover every day with a reconciled closeout; incomplete days remain unknown and are not converted to zero.");
            if (confirmedLostUnitsForProduct > 0)
            {
                warnings.Add($"The planning demand includes {confirmedLostUnitsForProduct} explicitly recorded out-of-stock unavailable units. This is a lower bound of observed lost demand; unrecorded customer attempts are not inferred.");
                warnings.Add("Purchase-order creation remains locked because stockout-censored demand recovery has not yet passed a separate historical validation.");
            }

            var overdueInboundUnits = inboundRows
                .Where(x => x.ProductId == key.ProductId && x.BranchId == key.BranchId &&
                    x.PlannedArrivalAtUtc <= asOfUtc)
                .Sum(x => x.OutstandingUnits);
            if (inboundByKey.GetValueOrDefault(key) > 0)
                warnings.Add("Only accepted and partially received supplier orders are considered inbound. Each supplier scenario includes only outstanding units with a future planned arrival inside that offer's lead-time horizon; unconfirmed ETAs use the original offer lead-time estimate.");
            if (overdueInboundUnits > 0)
                warnings.Add($"Overdue supplier inbound units ({overdueInboundUnits}) are excluded from inventory position until received or given a future supplier ETA.");
            if (missingDays > 0)
                warnings.Add($"Daily demand history is incomplete: {missingDays} of {lookbackDays} calendar days have no explicit observation. Missing dates are not assumed to be zero; lead-time supplier scenarios are withheld.");
            if (daysWithSales is > 0 and < 6)
                warnings.Add($"Sales were observed on only {daysWithSales} of {lookbackDays} days; supplier order scenarios are withheld until at least 6 selling days are observed. This is a minimum data gate, not forecast calibration.");
            if (!hasObservedSales)
                warnings.Add("No sales were recorded in the selected complete-day window; supplier recommendations were withheld because zero demand is not proof of zero future demand.");
            if (!forecastValidation.CanCreatePurchaseOrder)
                warnings.Add(forecastValidation.Status switch
                {
                    "NoBacktestSales" => "No product sales history was available for chronological backtesting; the engine will not create a purchase order from this product's recommendation.",
                    "OutsideBacktestScope" => "This product is outside the top 100 products by recorded sales volume included in the current backtest; purchase-order creation remains locked.",
                    "IncompleteObservationCoverage" => "Historical order rows do not prove complete daily sales coverage; purchase-order creation remains locked until explicit zero-sales observations are available.",
                "StockoutCensoredDemandNotValidated" => "Stockout-related unfulfilled demand was recorded, but a separate stockout-recovery backtest has not passed; purchase-order creation remains locked.",
                    "InsufficientEvaluationWindows" => $"Only {forecastValidation.EvaluationWindows} chronological backtest window(s) are available; at least 4 are required before converting this recommendation into a purchase order.",
                    "BaselineOutperformedMovingAverage" => "The moving-average forecast underperformed at least one naive baseline on historical out-of-sample daily WAPE; purchase-order creation is blocked for this product.",
                    _ => "Historical forecast metrics are insufficient to approve purchase-order creation."
                });
                        offer.SupplierBusinessId, offer.IsLocal, offer.UnitPrice, offer.Currency,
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
                warnings.Add("Accepted inbound units are counted without an expected-arrival date; arrival before the planning horizon is not verified.");
            if (daysWithSales is > 0 and < 6)
                warnings.Add($"Sales were observed on only {daysWithSales} of {lookbackDays} days; treat replenishment scenarios as low-coverage estimates, not calibrated demand forecasts.");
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
                observedDays, daysWithSales,
                samples.Length, daysWithSales,
                eligibleOnHand, inboundByKey.GetValueOrDefault(key),
                supplierScenarios, warnings, forecastValidation));
        }

        return new MerchantReplenishmentPlan(businessId, asOfUtc, lookbackDays,
            serviceLevelPercent, recommendations);
    }

    public async Task<IReadOnlyList<SupplierPurchaseOrder>> CreatePurchaseOrdersAsync(
        Guid businessId,
        Guid branchId,
        int serviceLevelPercent,
        int lookbackDays,
        IReadOnlyCollection<SelectedReplenishmentOrder> selectedOrders,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedOrders);
        if (selectedOrders.Count is < 1 or > 20 ||
            selectedOrders.Any(x => x.ProductId == Guid.Empty || x.SupplyOfferId == Guid.Empty) ||
            selectedOrders.Select(x => (x.ProductId, x.SupplyOfferId)).Distinct().Count() != selectedOrders.Count ||
            selectedOrders.Select(x => x.ProductId).Distinct().Count() != selectedOrders.Count)
            throw new ArgumentException("Select between one and twenty distinct product and supplier-offer recommendations.");

        // Rebuild the plan on the server. Never trust quantities or prices sent by the browser.
        var plan = await PlanAsync(
            businessId, branchId, serviceLevelPercent, lookbackDays, cancellationToken);
        var selected = new List<(Guid ProductId, Guid SupplyOfferId, Guid SupplierBusinessId, int Quantity, decimal UnitPrice, string Currency, int LeadTimeDays, int? MinimumOrderQuantity, int? OrderMultipleUnits)>();

        foreach (var item in selectedOrders)
        {
            var product = plan.Products.SingleOrDefault(x => x.ProductId == item.ProductId)
                ?? throw new InvalidOperationException("A selected product is no longer part of the replenishment plan.");
            if (product.ObservedDays < lookbackDays)
                throw new InvalidOperationException($"Daily demand observations are incomplete for {product.ProductName}; missing days cannot be assumed to be zero.");
            if (product.DaysWithSales < 6)
                throw new InvalidOperationException($"Insufficient observed selling days for {product.ProductName}; at least 6 days are required before creating a supplier order.");
            if (!product.ForecastValidation.CanCreatePurchaseOrder)
                throw new InvalidOperationException($"Historical forecast validation has not passed for {product.ProductName}; purchase-order creation is blocked.");

            var scenario = product.SupplierScenarios.SingleOrDefault(x => x.SupplyOfferId == item.SupplyOfferId)
                ?? throw new InvalidOperationException("A selected supplier offer is no longer eligible for this product and branch.");
            var calculation = scenario.Calculation;
            if (calculation.SuggestedOrderUnits <= 0 || !calculation.SupplierCanFulfilSuggestion)
                throw new InvalidOperationException("The selected scenario has no valid positive order quantity or the supplier cannot fulfil it.");

            selected.Add((item.ProductId, item.SupplyOfferId, scenario.SupplierBusinessId,
                calculation.SuggestedOrderUnits, scenario.UnitPrice, scenario.Currency,
                calculation.LeadTimeDays, calculation.MinimumOrderQuantity, calculation.OrderMultipleUnits));
        }

        var created = new List<SupplierPurchaseOrder>();
        var scopedBusinessId = BusinessId.Create(businessId);
        var scopedBranchId = BranchId.Create(branchId);
        var nowUtc = plan.GeneratedAtUtc;
        var asOfDate = DateOnly.FromDateTime(nowUtc);

        await db.ExecuteInSerializableTransactionAsync(async token =>
        {
            var branch = await db.Branches.FirstOrDefaultAsync(x =>
                x.Id == scopedBranchId && x.BusinessId == scopedBusinessId && x.IsActive, token);
            if (branch is null)
                throw new KeyNotFoundException("The selected branch is inactive or does not belong to this business.");

            var commissionPolicy = await db.B2BCommissionPolicies.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IsActive, token);
            if (commissionPolicy is null)
                throw new InvalidOperationException("B2B commission policy is not configured.");

            foreach (var item in selected)
            {
                var productId = ProductId.Create(item.ProductId);
                var aggregateRows = await db.BranchInventories.AsNoTracking()
                    .Where(x => x.BranchId == scopedBranchId && x.ProductId == productId)
                    .Select(x => x.Quantity - x.ReservedQuantity)
                    .ToListAsync(token);
                var aggregateAvailable = aggregateRows.Sum();

                var lotRows = await db.InventoryLots.AsNoTracking()
                    .Where(x => x.BranchId == scopedBranchId && x.ProductId == productId)
                    .Select(x => new
                    {
                        x.AvailableQuantity,
                        x.ExpiryDate,
                        x.StorageVerifiedAtUtc,
                        x.IsBlocked
                    })
                    .ToListAsync(token);
                var eligibleLotStock = lotRows
                    .Where(x => !x.IsBlocked && x.StorageVerifiedAtUtc.HasValue &&
                        x.AvailableQuantity > 0 && (!x.ExpiryDate.HasValue || x.ExpiryDate.Value >= asOfDate))
                    .Sum(x => x.AvailableQuantity);
                var eligibleOnHand = Math.Min(eligibleLotStock, aggregateAvailable);

                var inboundUnits = await db.SupplierPurchaseOrders
                    .Where(x => x.BuyerBusinessId == scopedBusinessId &&
                        x.DestinationBranchId == scopedBranchId &&
                        x.ProductId == productId && x.VariantId == null &&
                        (x.Status == SupplierPurchaseOrderStatus.Accepted ||
                         x.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                        (x.SupplierCommittedArrivalAtUtc ?? x.ExpectedArrivalAtUtc) > nowUtc &&
                        (x.SupplierCommittedArrivalAtUtc ?? x.ExpectedArrivalAtUtc) <= nowUtc.AddDays(item.LeadTimeDays))
                    .SumAsync(x => (int?)(x.OrderedUnits - x.ReceivedUnits), token) ?? 0;

                var plannedProduct = plan.Products.Single(x => x.ProductId == item.ProductId);
                var plannedScenario = plannedProduct.SupplierScenarios.Single(x => x.SupplyOfferId == item.SupplyOfferId);
                if (eligibleOnHand + inboundUnits != plannedScenario.Calculation.InventoryPositionUnits)
                    throw new InvalidOperationException("Inventory or open purchase orders changed after the recommendation was calculated. Refresh the plan and try again.");

                var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                    x.Id == item.SupplyOfferId && x.ProductId == productId &&
                    x.ProducerBusinessId != scopedBusinessId && x.IsVerified, token);
                if (offer is null ||
                    !await db.Businesses.AnyAsync(x =>
                        x.Id == offer.ProducerBusinessId && x.IsApproved &&
                        x.Status == BusinessStatus.Active, token))
                    throw new InvalidOperationException("The selected supplier offer is no longer verified or the supplier is inactive.");

                var hasBranchCoverage = await db.ProducerSupplyOfferBranchCoverages.AnyAsync(x =>
                    x.SupplyOfferId == offer.Id && x.BranchId == scopedBranchId && x.IsActive, token);
                if (!hasBranchCoverage)
                    throw new InvalidOperationException("Supplier delivery coverage for this branch was removed. Refresh the plan.");

                if (offer.ProducerBusinessId.Value != item.SupplierBusinessId ||
                    offer.UnitPrice != item.UnitPrice ||
                    !offer.Currency.Equals(item.Currency, StringComparison.OrdinalIgnoreCase) ||
                    offer.LeadTimeDays != item.LeadTimeDays ||
                    offer.MinimumOrderQuantity != item.MinimumOrderQuantity ||
                    offer.OrderMultipleUnits != item.OrderMultipleUnits)
                    throw new InvalidOperationException("Supplier terms changed after the recommendation was calculated. Refresh the plan.");

                var outstandingForOffer = await db.SupplierPurchaseOrders
                    .Where(x => x.SupplyOfferId == offer.Id &&
                        (x.Status == SupplierPurchaseOrderStatus.Submitted ||
                         x.Status == SupplierPurchaseOrderStatus.Accepted ||
                         x.Status == SupplierPurchaseOrderStatus.PartiallyReceived))
                    .SumAsync(x => (int?)(x.OrderedUnits - x.ReceivedUnits), token) ?? 0;
                if (item.Quantity > offer.AvailableUnits - outstandingForOffer)
                    throw new InvalidOperationException("Supplier capacity changed and can no longer fulfil the recommended quantity.");

                var order = SupplierPurchaseOrder.Submit(
                    scopedBusinessId, scopedBranchId, offer.ProducerBusinessId,
                    offer.Id, commissionPolicy.Id, productId, item.Quantity,
                    offer.UnitPrice, offer.Currency, commissionPolicy.Rate, nowUtc,
                    leadTimeDays: offer.LeadTimeDays);
                db.SupplierPurchaseOrders.Add(order);
                created.Add(order);
            }

            await db.SaveChangesAsync(token);
        }, cancellationToken);

        return created;
    }
}

public sealed record SelectedReplenishmentOrder(Guid ProductId, Guid SupplyOfferId);

public sealed record MerchantReplenishmentPlan(
    Guid BusinessId, DateTime GeneratedAtUtc, int LookbackDays, int ServiceLevelPercent,
    IReadOnlyList<MerchantProductReplenishment> Products);

public sealed record MerchantProductReplenishment(
    Guid ProductId, string ProductName, Guid BranchId, string BranchName,
    int ObservedDays, int DaysWithSales, int EligibleOnHandUnits, int AcceptedInboundUnits,
    IReadOnlyList<MerchantSupplierReplenishmentScenario> SupplierScenarios,
    IReadOnlyList<string> Warnings,
    MerchantProductForecastValidation ForecastValidation);

public sealed record MerchantSupplierReplenishmentScenario(
    Guid SupplierBusinessId,
    Guid SupplyOfferId,
    bool IsLocal,
    decimal UnitPrice,
    string Currency,
    LeadTimeReplenishmentResult Calculation);

public sealed record MerchantProductForecastValidation(
    int EvaluationWindows,
    decimal? MovingAverageDailyWapePercent,
    decimal? NaiveDailyWapePercent,
    decimal? SeasonalNaiveDailyWapePercent,
    bool? MovingAverageCompetitive,
    bool CanCreatePurchaseOrder,
    string Status);

public static class MerchantForecastCalibrationGate
{
    public static MerchantProductForecastValidation Evaluate(
        MerchantProductDemandBacktestResult? result,
        bool hasCompleteDailyObservations = false)
    {
        return result is null
            ? Evaluate(0, null, null, null, hasCompleteDailyObservations)
            : Evaluate(result.EvaluationWindows, result.DailyWapePercent,
                result.NaiveBaselineDailyWapePercent, result.SeasonalNaiveDailyWapePercent,
                hasCompleteDailyObservations);
    }

    // Conservative operational eligibility heuristic; not a significance test
    // and not evidence of scientific model superiority.
    public const int MinimumEvaluationWindows = 4;
    public const decimal MinimumRelativeWapeImprovement = 0.05m;

    public static MerchantProductForecastValidation Evaluate(
        int evaluationWindows,
        decimal? movingAverageDailyWapePercent,
        decimal? naiveDailyWapePercent,
        decimal? seasonalNaiveDailyWapePercent,
        bool hasCompleteDailyObservations = false)
    {
        if (evaluationWindows < 0)
            throw new ArgumentOutOfRangeException(nameof(evaluationWindows));

        var hasBothBaselines = naiveDailyWapePercent.HasValue &&
                               seasonalNaiveDailyWapePercent.HasValue;
        var bestBaseline = hasBothBaselines
            ? Math.Min(naiveDailyWapePercent!.Value, seasonalNaiveDailyWapePercent!.Value)
            : (decimal?)null;
        bool? competitive = movingAverageDailyWapePercent.HasValue && bestBaseline.HasValue
            ? movingAverageDailyWapePercent.Value <= bestBaseline.Value * (1m - MinimumRelativeWapeImprovement)
            : null;
        var canCreatePurchaseOrder = hasCompleteDailyObservations &&
            evaluationWindows >= MinimumEvaluationWindows && competitive == true;
        var status = !hasCompleteDailyObservations
            ? "IncompleteObservationCoverage"
            : evaluationWindows < MinimumEvaluationWindows
                ? "InsufficientEvaluationWindows"
                : !hasBothBaselines || !movingAverageDailyWapePercent.HasValue
                    ? "InsufficientMetricCoverage"
                    : competitive == false && movingAverageDailyWapePercent.Value > bestBaseline!.Value
                        ? "BaselineOutperformedMovingAverage"
                        : competitive == false
                            ? "InsufficientImprovementMargin"
                            : "ChronologicalBaselinePassed";

        return new MerchantProductForecastValidation(
            evaluationWindows, movingAverageDailyWapePercent, naiveDailyWapePercent,
            seasonalNaiveDailyWapePercent, competitive, canCreatePurchaseOrder, status);
    }
}

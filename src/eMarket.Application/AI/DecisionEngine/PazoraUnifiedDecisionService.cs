using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Procurement;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.AI.DecisionEngine;

public sealed class PazoraUnifiedDecisionService(
    IBusinessDbContext db,
    PazoraUnifiedDecisionEngine engine)
{
    private static readonly OrderStatus[] DemandStatuses =
    [
        OrderStatus.Paid, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered
    ];

    public async Task<UnifiedDecisionResult> PlanAsync(
        IReadOnlyCollection<Guid> branchIds, HouseholdDecisionPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Currency) || request.Needs is null ||
            branchIds is null || branchIds.Count == 0 || branchIds.Count > 20 ||
            branchIds.Any(x => x == Guid.Empty) || branchIds.Distinct().Count() != branchIds.Count)
            throw new ArgumentException("Select between one and twenty distinct valid branch IDs.");
        if (request.Needs is null || request.Needs.Count == 0 || request.Needs.Count > 100 ||
            request.Needs.Any(x => x.ProductId == Guid.Empty || x.RequiredUnits <= 0))
            throw new ArgumentException("At least one valid product need with a positive quantity is required.");

        var scopedBranchIds = branchIds.Select(BranchId.Create).ToArray();
        var branchIdValues = scopedBranchIds.Select(x => x.Value).ToArray();
        var activeBranches = await (
            from branch in db.Branches.AsNoTracking()
            join business in db.Businesses.AsNoTracking()
                on branch.BusinessId equals business.Id
            where scopedBranchIds.Contains(branch.Id) &&
                branch.IsActive &&
                business.IsApproved &&
                business.Status == BusinessStatus.Active
            select branch.Id)
            .ToListAsync(cancellationToken);
        if (activeBranches.Count != scopedBranchIds.Length)
            throw new KeyNotFoundException("One or more selected branches are inactive or unavailable.");

        var productIds = request.Needs.Select(x => ProductId.Create(x.ProductId)).Distinct().ToArray();
        var productIdValues = productIds.Select(x => x.Value).ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(x => productIds.Contains(x.Id) && !x.IsDeleted && x.Status == ProductStatus.Active)
            .ToListAsync(cancellationToken);
        if (products.Count != productIds.Length)
            throw new KeyNotFoundException("One or more requested products do not exist or are unavailable.");
        var productById = products.ToDictionary(x => x.Id.Value);

        var lots = await db.InventoryLots.AsNoTracking()
            .Where(x => scopedBranchIds.Contains(x.BranchId) && productIds.Contains(x.ProductId) && x.VariantId == null)
            .ToListAsync(cancellationToken);

        var asOfUtc = DateTime.UtcNow;
        var asOfDate = DateOnly.FromDateTime(asOfUtc);
        var salesStartUtc = asOfUtc.Date.AddDays(-7);
        var salesEndUtc = asOfUtc.Date;
        var salesRows = await db.Orders.AsNoTracking()
            .Where(x => x.BranchId != null &&
                branchIdValues.Contains(x.BranchId.Value) &&
                DemandStatuses.Contains(x.Status) &&
                x.CreatedAt >= salesStartUtc && x.CreatedAt < salesEndUtc)
            .SelectMany(order => order.Items.Select(item => new
            {
                ProductId = item.ProductId.Value,
                BranchId = order.BranchId!.Value,
                SoldAtUtc = order.CreatedAt,
                item.Quantity
            }))
            .Where(x => productIdValues.Contains(x.ProductId))
            .ToListAsync(cancellationToken);

        var demandRows = salesRows.Select(x => new DailyDemandObservation(
            x.ProductId, x.BranchId, DateOnly.FromDateTime(x.SoldAtUtc), x.Quantity)).ToList();
        var demand = demandRows.ToArray();

        var inboundRows = await (
            from purchaseOrder in db.SupplierPurchaseOrders.AsNoTracking()
            join branch in db.Branches.AsNoTracking()
                on purchaseOrder.DestinationBranchId equals branch.Id
            where branchIdValues.Contains(branch.Id.Value) &&
                purchaseOrder.BuyerBusinessId == branch.BusinessId &&
                productIds.Contains(purchaseOrder.ProductId) && purchaseOrder.VariantId == null &&
                (purchaseOrder.Status == SupplierPurchaseOrderStatus.Accepted ||
                 purchaseOrder.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                purchaseOrder.OrderedUnits > purchaseOrder.ReceivedUnits &&
                (purchaseOrder.SupplierCommittedArrivalAtUtc ?? purchaseOrder.ExpectedArrivalAtUtc) > asOfUtc &&
                (purchaseOrder.SupplierCommittedArrivalAtUtc ?? purchaseOrder.ExpectedArrivalAtUtc) <=
                    asOfUtc.AddDays(request.RetailPlanningHorizonDays)
                productIds.Contains(purchaseOrder.ProductId) &&
                (purchaseOrder.Status == SupplierPurchaseOrderStatus.Accepted ||
                 purchaseOrder.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                purchaseOrder.OrderedUnits > purchaseOrder.ReceivedUnits
            select new
            {
                ProductId = purchaseOrder.ProductId.Value,
                BranchId = purchaseOrder.DestinationBranchId.Value,
                OutstandingUnits = purchaseOrder.OrderedUnits - purchaseOrder.ReceivedUnits
            })
            .ToListAsync(cancellationToken);
        var inboundPurchaseOrders = inboundRows
            .Select(x => new InboundPurchaseOrderSnapshot(
                x.ProductId, x.BranchId, x.OutstandingUnits))
            .ToArray();

        var offers = await (
            from offer in db.ProducerSupplyOffers.AsNoTracking()
            join supplier in db.Businesses.AsNoTracking()
                on offer.ProducerBusinessId equals supplier.Id
            where offer.IsVerified &&
                offer.AvailableUnits > 0 &&
                productIds.Contains(offer.ProductId) && offer.VariantId == null &&
                supplier.IsApproved &&
                supplier.Status == BusinessStatus.Active &&
                db.ProducerSupplyOfferBranchCoverages.Any(coverage =>
                    coverage.SupplyOfferId == offer.Id &&
                    branchIdValues.Contains(coverage.BranchId.Value) && coverage.IsActive)
            select offer)
            .ToListAsync(cancellationToken);

        var offerIds = offers.Select(x => x.Id).ToArray();
        var coverageRows = await db.ProducerSupplyOfferBranchCoverages.AsNoTracking()
            .Where(x => offerIds.Contains(x.SupplyOfferId) &&
                branchIdValues.Contains(x.BranchId.Value) && x.IsActive)
            .Select(x => new { x.SupplyOfferId, BranchId = x.BranchId.Value })
                productIds.Contains(offer.ProductId) &&
                supplier.IsApproved &&
                supplier.Status == BusinessStatus.Active
            select offer)
            .ToListAsync(cancellationToken);
        var serviceableBranchesByOffer = coverageRows.GroupBy(x => x.SupplyOfferId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<Guid>)group.Select(x => x.BranchId).ToArray());

        var lotSnapshots = lots.Select(lot =>
        {
            var product = productById[lot.ProductId.Value];
            var status = lot.IsBlocked
                ? InventorySafetyStatus.Unsafe
                : lot.StorageVerifiedAtUtc.HasValue
                    ? InventorySafetyStatus.VerifiedSafe
                    : InventorySafetyStatus.Unknown;
            return new InventoryLotSnapshot(
                lot.Id, lot.ProductId.Value, lot.BranchId.Value, lot.LotCode,
                lot.AvailableQuantity, product.Price.Amount, product.Price.Currency.ToString(),
                lot.ExpiryDate, lot.StorageVerifiedAtUtc.HasValue, status, lot.UpdatedAtUtc);
        }).ToArray();

        var producerOffers = offers.Select(x => new LocalProducerOffer(
            x.ProducerBusinessId.Value, x.ProductId.Value, x.AvailableUnits,
            x.UnitPrice, x.Currency, x.LeadTimeDays, x.IsLocal, x.IsVerified,
            serviceableBranchesByOffer[x.Id],
            x.MinimumOrderQuantity, x.OrderMultipleUnits)).ToArray();

        var household = new HouseholdPlanningProfile(
            request.Budget, request.Currency, request.PlanningDays,
            request.MinimumRemainingShelfLifeDays,
            request.Needs.Select(x => new HouseholdProductNeed(x.ProductId, x.RequiredUnits, x.Priority)).ToArray());

        var result = engine.Evaluate(new UnifiedDecisionRequest(
            asOfDate, asOfUtc, household, lotSnapshots, demand, producerOffers,
            request.RetailPlanningHorizonDays, request.NearExpiryWindowDays,
            request.ProcurementBudget, request.PreferLocalProducers,
            inboundPurchaseOrders));

        var aggregateRows = await db.BranchInventories.AsNoTracking()
            .Where(x => scopedBranchIds.Contains(x.BranchId) && productIds.Contains(x.ProductId) && x.VariantId == null)
            .Select(x => new { BranchId = x.BranchId.Value, ProductId = x.ProductId.Value, Available = x.Quantity - x.ReservedQuantity })
            .ToListAsync(cancellationToken);
        var trackedByKey = lots.GroupBy(x => (BranchId: x.BranchId.Value, ProductId: x.ProductId.Value))
            .ToDictionary(x => x.Key, x => x.Sum(lot => lot.AvailableQuantity));
        var aggregateByKey = aggregateRows.GroupBy(x => (x.BranchId, x.ProductId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.Available));
        var warnings = result.Warnings.ToList();
        if (offers.Count == 0)
            warnings.Add("No verified supplier offer with explicit coverage for the selected branches was found; procurement suggestions remain uncovered.");
        else
            warnings.Add("Supplier offers are eligible only for branches explicitly covered by the supplier. The IsLocal flag is not treated as proof of branch serviceability.");
        if (inboundPurchaseOrders.Length > 0)
            warnings.Add("Only accepted or partially received inbound quantities with a future expected or supplier-committed ETA inside the selected planning horizon are included. Unconfirmed ETAs use the original supplier-offer lead-time estimate; overdue and out-of-horizon quantities are excluded.");
        if (offers.Count > 0)
            warnings.Add("Verified supplier offers do not declare branch delivery coverage; procurement allocations are candidate offers, not confirmation that a supplier can serve the selected branch.");
        if (inboundPurchaseOrders.Length > 0)
            warnings.Add("Accepted and partially received inbound quantities are included, but supplier purchase orders have no expected-arrival date; arrival before the planning horizon is not verified.");
        foreach (var row in aggregateByKey)
        {
            var tracked = trackedByKey.GetValueOrDefault(row.Key);
            if (row.Value > tracked)
                warnings.Add($"Branch {row.Key.BranchId}, product {row.Key.ProductId}: {row.Value - tracked} units remain in legacy untracked stock and were excluded from expiry-aware household allocation.");
        }

        var currency = request.Currency.Trim();
        foreach (var product in products.Where(x =>
            !string.Equals(x.Price.Currency.ToString(), currency, StringComparison.OrdinalIgnoreCase)))
            warnings.Add($"Product {product.Id.Value} uses {product.Price.Currency}; it was excluded because automatic foreign-exchange conversion is not configured.");

        return result with { Warnings = warnings };
    }
}

public sealed record HouseholdDecisionNeedRequest(Guid ProductId, int RequiredUnits, int Priority = 0);

public sealed record HouseholdDecisionPlanRequest(
    decimal Budget,
    string Currency,
    int PlanningDays,
    int MinimumRemainingShelfLifeDays,
    IReadOnlyList<HouseholdDecisionNeedRequest> Needs,
    int RetailPlanningHorizonDays = 14,
    int NearExpiryWindowDays = 7,
    decimal? ProcurementBudget = null,
    bool PreferLocalProducers = true);

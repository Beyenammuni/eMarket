using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Procurement;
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
        var activeBranches = await db.Branches.AsNoTracking()
            .Where(x => scopedBranchIds.Contains(x.Id) && x.IsActive)
            .Select(x => x.Id)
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
            .Where(x => scopedBranchIds.Contains(x.BranchId) && productIds.Contains(x.ProductId))
            .ToListAsync(cancellationToken);

        var asOfUtc = DateTime.UtcNow;
        var asOfDate = DateOnly.FromDateTime(asOfUtc);
        var salesStartUtc = asOfUtc.AddDays(-7);
        var salesRows = await db.Orders.AsNoTracking()
            .Where(x => x.BranchId != null &&
                branchIdValues.Contains(x.BranchId.Value) &&
                DemandStatuses.Contains(x.Status) &&
                x.CreatedAt >= salesStartUtc && x.CreatedAt < asOfUtc)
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
        for (var offset = 1; offset <= 7; offset++)
        {
            var observationDate = DateOnly.FromDateTime(asOfUtc.AddDays(-offset));
            foreach (var selectedBranchId in branchIdValues)
            foreach (var productIdValue in productIdValues)
            {
                if (!demandRows.Any(x => x.BranchId == selectedBranchId &&
                    x.ProductId == productIdValue && x.Date == observationDate))
                    demandRows.Add(new DailyDemandObservation(productIdValue, selectedBranchId, observationDate, 0));
            }
        }
        var demand = demandRows.ToArray();

        var offers = await db.ProducerSupplyOffers.AsNoTracking()
            .Where(x => x.IsVerified && x.AvailableUnits > 0 && productIds.Contains(x.ProductId))
            .ToListAsync(cancellationToken);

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
            x.UnitPrice, x.Currency, x.LeadTimeDays, x.IsLocal, x.IsVerified)).ToArray();

        // Only accepted orders with unreceived units are reliable inbound supply.
        // Submitted, rejected, cancelled and fully received orders are deliberately excluded.
        var inboundPurchaseOrders = await db.SupplierPurchaseOrders.AsNoTracking()
            .Where(x => branchIdValues.Contains(x.DestinationBranchId.Value) &&
                productIdValues.Contains(x.ProductId.Value) &&
                (x.Status == SupplierPurchaseOrderStatus.Accepted ||
                 x.Status == SupplierPurchaseOrderStatus.PartiallyReceived) &&
                x.OrderedUnits > x.ReceivedUnits)
            .Select(x => new InboundPurchaseOrderSnapshot(
                x.ProductId.Value, x.DestinationBranchId.Value, x.OrderedUnits - x.ReceivedUnits))
            .ToListAsync(cancellationToken);

        var household = new HouseholdPlanningProfile(
            request.Budget, request.Currency, request.PlanningDays,
            request.MinimumRemainingShelfLifeDays,
            request.Needs.Select(x => new HouseholdProductNeed(x.ProductId, x.RequiredUnits, x.Priority)).ToArray());

        var result = engine.Evaluate(new UnifiedDecisionRequest(
            asOfDate, asOfUtc, household, lotSnapshots, demand, producerOffers,
            request.RetailPlanningHorizonDays, request.NearExpiryWindowDays,
            request.ProcurementBudget, request.PreferLocalProducers, inboundPurchaseOrders));

        var aggregateRows = await db.BranchInventories.AsNoTracking()
            .Where(x => scopedBranchIds.Contains(x.BranchId) && productIds.Contains(x.ProductId))
            .Select(x => new { BranchId = x.BranchId.Value, ProductId = x.ProductId.Value, Available = x.Quantity - x.ReservedQuantity })
            .ToListAsync(cancellationToken);
        var trackedByKey = lots.GroupBy(x => (BranchId: x.BranchId.Value, ProductId: x.ProductId.Value))
            .ToDictionary(x => x.Key, x => x.Sum(lot => lot.AvailableQuantity));
        var aggregateByKey = aggregateRows.GroupBy(x => (x.BranchId, x.ProductId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.Available));
        var warnings = result.Warnings.ToList();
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

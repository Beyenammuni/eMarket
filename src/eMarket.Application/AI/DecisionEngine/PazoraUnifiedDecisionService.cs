using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;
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
        Guid businessId, Guid branchId, HouseholdDecisionPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (businessId == Guid.Empty || branchId == Guid.Empty)
            throw new ArgumentException("Business and branch IDs are required.");

        var scopedBusinessId = BusinessId.Create(businessId);
        var scopedBranchId = BranchId.Create(branchId);
        var branchExists = await db.Branches.AsNoTracking().AnyAsync(x =>
            x.Id == scopedBranchId && x.BusinessId == scopedBusinessId && x.IsActive, cancellationToken);
        if (!branchExists)
            throw new KeyNotFoundException("The selected active branch does not belong to this business.");

        var productIds = request.Needs.Select(x => ProductId.Create(x.ProductId)).Distinct().ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(x => productIds.Contains(x.Id) && x.BusinessId == scopedBusinessId && !x.IsDeleted)
            .ToListAsync(cancellationToken);
        if (products.Count != productIds.Length)
            throw new KeyNotFoundException("One or more requested products do not belong to the selected business.");

        var productById = products.ToDictionary(x => x.Id.Value);
        var lots = await db.InventoryLots.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId && productIds.Contains(x.ProductId))
            .ToListAsync(cancellationToken);

        var asOfUtc = DateTime.UtcNow;
        var asOfDate = DateOnly.FromDateTime(asOfUtc);
        var salesStartUtc = asOfUtc.AddDays(-7);
        var salesRows = await db.Orders.AsNoTracking()
            .Where(x => x.BusinessId == scopedBusinessId &&
                x.BranchId == scopedBranchId &&
                DemandStatuses.Contains(x.Status) &&
                x.CreatedAt >= salesStartUtc && x.CreatedAt < asOfUtc)
            .SelectMany(order => order.Items.Select(item => new
            {
                ProductId = item.ProductId.Value,
                SoldAtUtc = order.CreatedAt,
                item.Quantity
            }))
            .ToListAsync(cancellationToken);

        var demand = salesRows.Select(x => new DailyDemandObservation(
            x.ProductId, branchId, DateOnly.FromDateTime(x.SoldAtUtc), x.Quantity)).ToArray();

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

        var household = new HouseholdPlanningProfile(
            request.Budget, request.Currency, request.PlanningDays,
            request.MinimumRemainingShelfLifeDays,
            request.Needs.Select(x => new HouseholdProductNeed(x.ProductId, x.RequiredUnits, x.Priority)).ToArray());

        var result = engine.Evaluate(new UnifiedDecisionRequest(
            asOfDate, asOfUtc, household, lotSnapshots, demand, producerOffers,
            request.RetailPlanningHorizonDays, request.NearExpiryWindowDays,
            request.ProcurementBudget, request.PreferLocalProducers));

        var aggregateRows = await db.BranchInventories.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId && productIds.Contains(x.ProductId))
            .Select(x => new { ProductId = x.ProductId.Value, Available = x.Quantity - x.ReservedQuantity })
            .ToListAsync(cancellationToken);
        var trackedByProduct = lots.GroupBy(x => x.ProductId.Value)
            .ToDictionary(x => x.Key, x => x.Sum(lot => lot.QuantityRemaining));
        var aggregateByProduct = aggregateRows.GroupBy(x => x.ProductId)
            .ToDictionary(x => x.Key, x => x.Sum(row => row.Available));
        var warnings = result.Warnings.ToList();
        foreach (var productIdValue in productIds.Select(x => x.Value))
        {
            var aggregate = aggregateByProduct.GetValueOrDefault(productIdValue);
            var tracked = trackedByProduct.GetValueOrDefault(productIdValue);
            if (aggregate > tracked)
                warnings.Add($"Product {productIdValue}: {aggregate - tracked} units remain in legacy untracked stock and were excluded from expiry-aware household allocation.");
        }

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

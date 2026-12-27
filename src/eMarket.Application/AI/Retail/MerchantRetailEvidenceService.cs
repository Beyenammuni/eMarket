using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.AI.Retail;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.AI.Retail;

/// <summary>
/// Authorized, append-only write path for merchant evidence.
/// It intentionally does not infer zero-sales observations from missing order rows.
/// </summary>
public sealed class MerchantRetailEvidenceService(
    IBusinessDbContext db,
    ICurrentUser currentUser,
    IBusinessAuthorization authorization)
{
    public async Task<Guid> RecordDailyCloseoutAsync(
        Guid businessId, Guid branchId, DateOnly businessDate,
        string timeZoneId, string source, string idempotencyKey,
        DateTime closedAtUtc,
        string reconciliationStatus = "Reconciled",
        string? externalReference = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureBranchAccessAsync(businessId, branchId, cancellationToken);

        var existingByKey = await db.MerchantDailyCloseouts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BusinessId == businessId &&
                x.IdempotencyKey == idempotencyKey, cancellationToken);
        if (existingByKey is not null)
        {
            if (existingByKey.BranchId != branchId || existingByKey.BusinessDate != businessDate ||
                existingByKey.TimeZoneId != timeZoneId || existingByKey.Source != source ||
                existingByKey.ReconciliationStatus != reconciliationStatus ||
                existingByKey.ExternalReference != externalReference)
                throw new InvalidOperationException("The idempotency key was already used for a different closeout payload.");
            return existingByKey.Id;
        }

        var existingDay = await db.MerchantDailyCloseouts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BusinessId == businessId &&
                x.BranchId == branchId && x.BusinessDate == businessDate, cancellationToken);
        if (existingDay is not null)
            throw new InvalidOperationException("This branch business day already has a closeout. Corrections must use an audited correction workflow.");

        var closeout = MerchantDailyCloseout.Create(
            businessId, branchId, businessDate, timeZoneId, source,
            idempotencyKey, closedAtUtc, currentUser.UserId?.Value,
            reconciliationStatus, externalReference);
        db.MerchantDailyCloseouts.Add(closeout);
        await SaveEvidenceAsync(cancellationToken);
        return closeout.Id;
    }

    public async Task<Guid> RecordDailySalesObservationAsync(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateOnly businessDate, int unitsSold, int returnedUnits, int cancelledUnits,
        decimal grossRevenue, decimal netRevenue, decimal discountAmount,
        string currency, bool isComplete, bool isExplicitZeroSales,
        string source, string sourceRecordKey, DateTime observedAtUtc,
        Guid? closeoutId = null, CancellationToken cancellationToken = default)
    {
        await EnsureProductScopeAsync(businessId, branchId, productId, variantId, cancellationToken);

        var existing = await db.MerchantDailySalesObservations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BusinessId == businessId &&
                x.SourceRecordKey == sourceRecordKey, cancellationToken);
        if (existing is not null)
        {
            if (existing.BranchId != branchId || existing.ProductId != productId ||
                existing.VariantId != variantId || existing.BusinessDate != businessDate ||
                existing.UnitsSold != unitsSold || existing.ReturnedUnits != returnedUnits ||
                existing.CancelledUnits != cancelledUnits || existing.GrossRevenue != grossRevenue ||
                existing.NetRevenue != netRevenue || existing.DiscountAmount != discountAmount ||
                existing.Currency != currency.Trim().ToUpperInvariant() ||
                existing.IsComplete != isComplete || existing.IsExplicitZeroSales != isExplicitZeroSales ||
                existing.Source != source || existing.ObservedAtUtc != observedAtUtc ||
                existing.CloseoutId != closeoutId)
                throw new InvalidOperationException("The source record key was already used for a different sales observation payload.");
            return existing.Id;
        }

        if (closeoutId.HasValue)
        {
            var closeoutMatches = await db.MerchantDailyCloseouts.AsNoTracking()
                .AnyAsync(x => x.Id == closeoutId.Value && x.BusinessId == businessId &&
                    x.BranchId == branchId && x.BusinessDate == businessDate &&
                    x.ReconciliationStatus == "Reconciled", cancellationToken);
            if (!closeoutMatches)
                throw new InvalidOperationException("The referenced closeout is missing, unreconciled, or belongs to another branch or date.");
        }
        if (isExplicitZeroSales && !closeoutId.HasValue)
            throw new InvalidOperationException("An explicit zero-sales observation requires a reconciled closeout.");

        var observation = MerchantDailySalesObservation.Create(
            businessId, branchId, productId, variantId, businessDate,
            unitsSold, returnedUnits, cancelledUnits, grossRevenue, netRevenue,
            discountAmount, currency, isComplete, isExplicitZeroSales,
            source, sourceRecordKey, observedAtUtc, closeoutId);
        db.MerchantDailySalesObservations.Add(observation);
        await SaveEvidenceAsync(cancellationToken);
        return observation.Id;
    }

    public async Task<Guid> RecordAvailabilityAsync(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime capturedAtUtc, int onHandUnits, int reservedUnits,
        int sellableUnits, string source, string sourceRecordKey,
        CancellationToken cancellationToken = default)
    {
        await EnsureProductScopeAsync(businessId, branchId, productId, variantId, cancellationToken);
        var existing = await db.MerchantInventoryAvailabilityObservations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BusinessId == businessId &&
                x.SourceRecordKey == sourceRecordKey, cancellationToken);
        if (existing is not null)
        {
            if (existing.BranchId != branchId || existing.ProductId != productId ||
                existing.VariantId != variantId || existing.CapturedAtUtc != capturedAtUtc ||
                existing.OnHandUnits != onHandUnits || existing.ReservedUnits != reservedUnits ||
                existing.SellableUnits != sellableUnits || existing.Source != source)
                throw new InvalidOperationException("The source record key was already used for a different availability observation payload.");
            return existing.Id;
        }

        var observation = MerchantInventoryAvailabilityObservation.Create(
            businessId, branchId, productId, variantId, capturedAtUtc,
            onHandUnits, reservedUnits, sellableUnits, source, sourceRecordKey);
        db.MerchantInventoryAvailabilityObservations.Add(observation);
        await SaveEvidenceAsync(cancellationToken);
        return observation.Id;
    }

    public async Task<Guid> RecordUnfulfilledDemandAsync(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime occurredAtUtc, int requestedUnits, int fulfilledUnits,
        int unavailableUnits, string reason, string source, string sourceEventKey,
        CancellationToken cancellationToken = default)
    {
        await EnsureProductScopeAsync(businessId, branchId, productId, variantId, cancellationToken);
        var existing = await db.MerchantUnfulfilledDemandEvents.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BusinessId == businessId &&
                x.SourceEventKey == sourceEventKey, cancellationToken);
        if (existing is not null)
        {
            if (existing.BranchId != branchId || existing.ProductId != productId ||
                existing.VariantId != variantId || existing.OccurredAtUtc != occurredAtUtc ||
                existing.RequestedUnits != requestedUnits || existing.FulfilledUnits != fulfilledUnits ||
                existing.UnavailableUnits != unavailableUnits || existing.Reason != reason ||
                existing.Source != source)
                throw new InvalidOperationException("The source event key was already used for a different demand event payload.");
            return existing.Id;
        }

        var demandEvent = MerchantUnfulfilledDemandEvent.Create(
            businessId, branchId, productId, variantId, occurredAtUtc,
            requestedUnits, fulfilledUnits, unavailableUnits, reason, source, sourceEventKey);
        db.MerchantUnfulfilledDemandEvents.Add(demandEvent);
        await SaveEvidenceAsync(cancellationToken);
        return demandEvent.Id;
    }

    private async Task SaveEvidenceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is Microsoft.Data.SqlClient.SqlException
            {
                Number: 2601 or 2627 or 547
            })
        {
            throw new InvalidOperationException(
                "A duplicate or conflicting evidence write was rejected by the database. Retry using the original idempotency key or reconcile the source record.",
                exception);
        }
    }

    private async Task EnsureBranchAccessAsync(
        Guid businessId, Guid branchId, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedAccessException("Authentication is required.");
        if (businessId == Guid.Empty || branchId == Guid.Empty)
            throw new ArgumentException("Business and branch are required.");
        if (!await authorization.HasPermissionAsync(
            BusinessId.Create(businessId), Permissions.Products.ManageStock, cancellationToken))
            throw new UnauthorizedAccessException("You do not have permission to manage stock for this business.");

        var branchExists = await db.Branches.AsNoTracking().AnyAsync(
            x => x.Id == BranchId.Create(branchId) &&
                 x.BusinessId == BusinessId.Create(businessId) && x.IsActive,
            cancellationToken);
        if (!branchExists)
            throw new KeyNotFoundException("The branch is inactive or does not belong to this business.");
    }

    private async Task EnsureProductScopeAsync(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        CancellationToken cancellationToken)
    {
        await EnsureBranchAccessAsync(businessId, branchId, cancellationToken);
        if (productId == Guid.Empty)
            throw new ArgumentException("A product is required.", nameof(productId));

        var productExists = await db.Products.AsNoTracking().AnyAsync(
            x => x.Id == ProductId.Create(productId) &&
                 x.BusinessId == BusinessId.Create(businessId) &&
                 !x.IsDeleted &&
                 (!variantId.HasValue || x.Variants.Any(v => v.Id == variantId.Value)),
            cancellationToken);
        if (!productExists)
            throw new KeyNotFoundException("The product or variant does not belong to this business.");
    }
}

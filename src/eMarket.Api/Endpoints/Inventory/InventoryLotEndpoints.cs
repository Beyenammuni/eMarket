using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Identity;
using eMarket.Domain.Businesses.Entities;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Inventory;

public static class InventoryLotEndpoints
{
    public static IEndpointRouteBuilder MapInventoryLotEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/seller/inventory/lots", async (
            ReceiveInventoryLotRequest request,
            ICurrentUser currentUser,
            IBusinessAuthorization authorization,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (request.BusinessId == Guid.Empty || request.BranchId == Guid.Empty ||
                request.ProductId == Guid.Empty || request.Quantity <= 0)
                return Results.BadRequest(new { Error = "Business, branch, product and positive quantity are required." });

            var businessId = BusinessId.Create(request.BusinessId);
            if (!await authorization.HasPermissionAsync(businessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var branch = await db.Branches.FirstOrDefaultAsync(x =>
                x.Id.Value == request.BranchId && x.BusinessId == businessId && x.IsActive, ct);
            if (branch is null)
                return Results.BadRequest(new { Error = "The branch is not active or does not belong to this business." });

            var product = await db.Products
                .Include(x => x.Variants)
                .FirstOrDefaultAsync(x =>
                    x.Id.Value == request.ProductId &&
                    x.BusinessId == businessId &&
                    !x.IsDeleted, ct);
            if (product is null)
                return Results.BadRequest(new { Error = "The product does not belong to this business." });

            if (request.VariantId.HasValue &&
                !product.Variants.Any(variant =>
                    variant.Id == request.VariantId.Value && variant.IsActive))
            {
                return Results.BadRequest(new
                {
                    Error = "The selected variant is not active or does not belong to this product."
                });
            }

            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var duplicate = await db.InventoryLots.AnyAsync(x =>
                        x.BranchId == branch.Id && x.LotCode == request.LotCode.Trim(), token);
                    if (duplicate)
                        throw new InvalidOperationException("A lot with this code already exists in the selected branch.");

                    var inventory = await db.BranchInventories.FirstOrDefaultAsync(x =>
                        x.BranchId == branch.Id && x.ProductId == product.Id && x.VariantId == request.VariantId, token);
                    if (inventory is null)
                    {
                        inventory = BranchInventory.Create(branch.Id, product.Id, request.VariantId, request.Quantity);
                        db.BranchInventories.Add(inventory);
                    }
                    else
                    {
                        inventory.IncreaseStock(request.Quantity);
                    }

                    var lot = InventoryLot.Receive(branch.Id, product.Id, request.VariantId,
                        request.LotCode, DateTime.UtcNow, request.ExpiryDate, request.Quantity, request.StorageCondition,
                        request.UnitCost, request.CostCurrency);
                    db.InventoryLots.Add(lot);
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            return Results.Created("/api/seller/inventory/lots",
                new { request.BranchId, request.ProductId, request.LotCode, request.Quantity,
                    request.ExpiryDate, StorageVerified = false,
                    Message = "Lot received. It remains unavailable for recommendations until storage is explicitly verified." });
        })
        .RequireAuthorization()
        .WithName("ReceiveInventoryLot")
        .WithTags("Seller Inventory");

        app.MapPost("/api/seller/inventory/lots/{lotId:guid}/verify-storage", async (
            Guid lotId, VerifyInventoryLotStorageRequest request,
            Guid businessId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (lotId == Guid.Empty || businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid lot and business IDs are required." });

            var scopedBusinessId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var lot = await db.InventoryLots.FirstOrDefaultAsync(x => x.Id == lotId, ct);
            if (lot is null)
                return Results.NotFound();
            var branchBelongsToBusiness = await db.Branches.AnyAsync(x =>
                x.Id == lot.BranchId && x.BusinessId == scopedBusinessId && x.IsActive, ct);
            if (!branchBelongsToBusiness)
                return Results.NotFound();

            try
            {
                lot.VerifyStorage(request.VerificationNote, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            return Results.Ok(new { LotId = lot.Id, StorageVerifiedAtUtc = lot.StorageVerifiedAtUtc });
        })
        .RequireAuthorization()
        .WithName("VerifyInventoryLotStorage")
        .WithTags("Seller Inventory");

        app.MapPost("/api/seller/inventory/lots/{lotId:guid}/block", async (
            Guid lotId, BlockInventoryLotRequest request,
            Guid businessId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (lotId == Guid.Empty || businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid lot and business IDs are required." });

            var scopedBusinessId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var lot = await db.InventoryLots.FirstOrDefaultAsync(x => x.Id == lotId, ct);
            if (lot is null)
                return Results.NotFound();
            var branchBelongsToBusiness = await db.Branches.AnyAsync(x =>
                x.Id == lot.BranchId && x.BusinessId == scopedBusinessId && x.IsActive, ct);
            if (!branchBelongsToBusiness)
                return Results.NotFound();

            try
            {
                lot.Block(request.Reason, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }
            return Results.Ok(new { LotId = lot.Id, lot.IsBlocked, lot.BlockReason });
        })
        .RequireAuthorization()
        .WithName("BlockInventoryLot")
        .WithTags("Seller Inventory");


        app.MapPost("/api/seller/inventory/lots/{lotId:guid}/write-off", async (
            Guid lotId, WriteOffInventoryLotRequest request,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (lotId == Guid.Empty || request.BusinessId == Guid.Empty ||
                request.RequestId == Guid.Empty || request.Quantity <= 0 ||
                !Enum.IsDefined(request.Reason))
                return Results.BadRequest(new { Error = "Valid business, request, reason and positive quantity are required." });
            if (request.Note is { Length: > 500 })
                return Results.BadRequest(new { Error = "The note cannot exceed 500 characters." });

            var businessId = BusinessId.Create(request.BusinessId);
            if (!await authorization.HasPermissionAsync(businessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var duplicateRequest = false;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var normalizedNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
                    var existingWriteOff = await db.InventoryWriteOffs.FirstOrDefaultAsync(x =>
                        x.BusinessId == businessId.Value &&
                        x.RequestId == request.RequestId, token);

                    if (existingWriteOff is not null)
                    {
                        var matchesOriginalRequest =
                            existingWriteOff.InventoryLotId == lotId &&
                            existingWriteOff.Quantity == request.Quantity &&
                            existingWriteOff.Reason == (int)request.Reason &&
                            string.Equals(existingWriteOff.Note, normalizedNote, StringComparison.Ordinal);

                        if (!matchesOriginalRequest)
                            throw new InvalidOperationException(
                                "This request ID was already used for a different inventory write-off.");

                        duplicateRequest = true;
                        return;
                    }

                    var lot = await db.InventoryLots.FirstOrDefaultAsync(x => x.Id == lotId, token);
                    if (lot is null)
                        throw new KeyNotFoundException("Inventory lot was not found.");

                    var branch = await db.Branches.FirstOrDefaultAsync(x =>
                        x.Id == lot.BranchId && x.BusinessId == businessId && x.IsActive, token);
                    if (branch is null)
                        throw new UnauthorizedAccessException("The lot does not belong to an active branch of this business.");

                    var productExists = await db.Products.AnyAsync(x =>
                        x.Id == lot.ProductId && x.BusinessId == businessId && !x.IsDeleted, token);
                    if (!productExists)
                        throw new UnauthorizedAccessException("The lot product does not belong to this business.");



                    var inventory = await db.BranchInventories.FirstOrDefaultAsync(x =>
                        x.BranchId == lot.BranchId &&
                        x.ProductId == lot.ProductId &&
                        x.VariantId == lot.VariantId, token);
                    if (inventory is null)
                        throw new InvalidOperationException("Matching branch inventory was not found; no stock was changed.");

                    if (request.Quantity > lot.AvailableQuantity ||
                        request.Quantity > inventory.AvailableQuantity)
                        throw new InvalidOperationException("Write-off quantity exceeds available, unreserved stock.");

                    var now = DateTime.UtcNow;
                    lot.RemoveAvailableQuantity(request.Quantity, now);
                    inventory.DecreaseStock(request.Quantity);

                    db.InventoryWriteOffs.Add(InventoryWriteOff.Create(
                        businessId.Value,
                        request.RequestId,
                        lot.BranchId.Value,
                        lot.Id,
                        lot.ProductId.Value,
                        lot.VariantId,
                        currentUser.UserId.Value,
                        request.Quantity,
                        (int)request.Reason,
                        normalizedNote,
                        now));

                    var description = $"requestId={request.RequestId:D}; lotId={lot.Id:D}; branchId={lot.BranchId.Value:D}; productId={lot.ProductId.Value:D}; variantId={lot.VariantId?.ToString("D") ?? "none"}; quantity={request.Quantity}; reason={request.Reason}; note={normalizedNote ?? string.Empty}";
                    db.BusinessActivityLogs.Add(BusinessActivityLog.Create(
                        businessId, currentUser.UserId, null,
                        "InventoryLotWrittenOff", description));
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.NotFound();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new
                {
                    Error = "Inventory changed during the write-off. Refresh the lot and retry with a new request ID."
                });
            }
            catch (DbUpdateException)
            {
                return Results.Conflict(new
                {
                    Error = "The write-off request could not be committed because its request ID may already exist. Refresh the write-off history before retrying."
                });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            return Results.Ok(new {
                LotId = lotId,
                request.Quantity,
                request.Reason,
                request.RequestId,
                AlreadyProcessed = duplicateRequest,
                Message = duplicateRequest
                    ? "This identical write-off request was already processed; no additional stock was changed."
                    : "Write-off recorded; lot and branch stock were reduced atomically."
            });
        })
        .RequireAuthorization()
        .WithName("WriteOffInventoryLot")
        .WithTags("Seller Inventory");

        app.MapGet("/api/seller/inventory/write-offs", async (
            Guid businessId, Guid? branchId, DateTime? fromUtc, DateTime? toUtc,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty ||
                (branchId.HasValue && branchId.Value == Guid.Empty) ||
                (fromUtc.HasValue && fromUtc.Value.Kind != DateTimeKind.Utc) ||
                (toUtc.HasValue && toUtc.Value.Kind != DateTimeKind.Utc) ||
                (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value))
                return Results.BadRequest(new { Error = "Valid business, branch and UTC date range are required." });

            var scopedBusinessId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            if (branchId.HasValue)
            {
                var branchExists = await db.Branches.AsNoTracking().AnyAsync(x =>
                    x.Id.Value == branchId.Value && x.BusinessId == scopedBusinessId && x.IsActive, ct);
                if (!branchExists)
                    return Results.BadRequest(new { Error = "The selected branch is not active or does not belong to this business." });
            }

            var query = db.InventoryWriteOffs.AsNoTracking()
                .Where(x => x.BusinessId == scopedBusinessId.Value);
            if (branchId.HasValue)
                query = query.Where(x => x.BranchId == branchId.Value);
            if (fromUtc.HasValue)
                query = query.Where(x => x.CreatedAtUtc >= fromUtc.Value);
            if (toUtc.HasValue)
                query = query.Where(x => x.CreatedAtUtc <= toUtc.Value);

            var entries = await query
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(200)
                .Select(x => new
                {
                    x.Id,
                    x.RequestId,
                    x.BranchId,
                    x.InventoryLotId,
                    x.ProductId,
                    x.VariantId,
                    x.ActorUserId,
                    x.Quantity,
                    x.Reason,
                    x.Note,
                    x.CreatedAtUtc
                })
                .ToListAsync(ct);

            return Results.Ok(new
            {
                BusinessId = businessId,
                BranchId = branchId,
                FromUtc = fromUtc,
                ToUtc = toUtc,
                MaximumRecords = 200,
                Records = entries
            });
        })
        .RequireAuthorization()
        .WithName("GetInventoryWriteOffHistory")
        .WithTags("Seller Inventory");

        app.MapGet("/api/seller/inventory/lots", async (
            Guid businessId, Guid? branchId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid businessId is required." });

            var scopedBusinessId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var branches = db.Branches.AsNoTracking().Where(x =>
            x.BusinessId == scopedBusinessId && x.IsActive);
            if (branchId.HasValue)
            {
                var scopedBranchId = BranchId.Create(branchId.Value);
                branches = branches.Where(x => x.Id == scopedBranchId);
            }
            var allowedBranchIds = await branches.Select(x => x.Id).ToListAsync(ct);
            if (branchId.HasValue && allowedBranchIds.Count == 0)
                return Results.BadRequest(new { Error = "The selected branch is not active or does not belong to this business." });

            var lots = await db.InventoryLots.AsNoTracking()
                .Where(x => allowedBranchIds.Contains(x.BranchId))
                .OrderBy(x => x.ExpiryDate ?? DateOnly.MaxValue)
                .ThenBy(x => x.ReceivedAtUtc)
                .Select(x => new
                {
                    x.Id, BranchId = x.BranchId.Value, ProductId = x.ProductId.Value,
                    x.VariantId, x.LotCode, x.ReceivedAtUtc, x.ExpiryDate,
                    x.QuantityReceived, x.QuantityRemaining, x.ReservedQuantity,
                    AvailableQuantity = x.QuantityRemaining - x.ReservedQuantity,
                    x.StorageCondition, x.UnitCost, x.CostCurrency, x.StorageVerifiedAtUtc, x.IsBlocked, x.BlockReason,
                    x.CreatedAtUtc, x.UpdatedAtUtc
                }).ToListAsync(ct);

            return Results.Ok(new { BusinessId = businessId, Lots = lots });
        })
        .RequireAuthorization()
        .WithName("GetInventoryLots")
        .WithTags("Seller Inventory");

        return app;
    }
}

public sealed record ReceiveInventoryLotRequest(
    Guid BusinessId, Guid BranchId, Guid ProductId, string LotCode,
    int Quantity, DateOnly? ExpiryDate, string? StorageCondition, Guid? VariantId,
    decimal? UnitCost = null, string? CostCurrency = null);

public sealed record VerifyInventoryLotStorageRequest(string? VerificationNote);
public sealed record BlockInventoryLotRequest(string Reason);
public enum InventoryWriteOffReason
{
    Damaged = 1,
    Expired = 2,
    Lost = 3,
    QualityRejected = 4,
    Other = 5
}
public sealed record WriteOffInventoryLotRequest(
    Guid BusinessId, Guid RequestId, int Quantity,
    InventoryWriteOffReason Reason, string? Note);

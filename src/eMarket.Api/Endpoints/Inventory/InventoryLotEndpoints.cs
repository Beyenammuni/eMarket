using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Inventory.Entities;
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

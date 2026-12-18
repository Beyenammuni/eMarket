using System.Globalization;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Procurement;

public static class SupplierPurchaseOrderEndpoints
{
    public static IEndpointRouteBuilder MapSupplierPurchaseOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/b2b/purchase-orders", async (
            CreateSupplierPurchaseOrderRequest request,
            IConfiguration configuration,
            ICurrentUser currentUser,
            IBusinessAuthorization authorization,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (request.BuyerBusinessId == Guid.Empty || request.DestinationBranchId == Guid.Empty ||
                request.SupplyOfferId == Guid.Empty || request.Quantity <= 0)
                return Results.BadRequest(new { Error = "Buyer, destination branch, offer and positive quantity are required." });

            if (!decimal.TryParse(configuration["Marketplace:B2BCommissionRate"],
                NumberStyles.Number, CultureInfo.InvariantCulture, out var commissionRate) ||
                commissionRate < 0 || commissionRate > 100)
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B commission policy is not configured",
                    detail: "Set Marketplace:B2BCommissionRate to a negotiated percentage between 0 and 100 before accepting B2B orders.");

            var buyerId = BusinessId.Create(request.BuyerBusinessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            SupplierPurchaseOrder? created = null;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var branch = await db.Branches.FirstOrDefaultAsync(x =>
                        x.Id.Value == request.DestinationBranchId &&
                        x.BusinessId == buyerId && x.IsActive, token);
                    if (branch is null)
                        throw new InvalidOperationException("Destination branch is not active or does not belong to the buyer.");

                    var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                        x.Id == request.SupplyOfferId && x.IsVerified && x.AvailableUnits > 0, token);
                    if (offer is null)
                        throw new KeyNotFoundException("Verified supply offer was not found.");

                    if (offer.ProducerBusinessId == buyerId)
                        throw new InvalidOperationException("A business cannot place a purchase order with itself.");

                    var supplierActive = await db.Businesses.AnyAsync(x =>
                        x.Id == offer.ProducerBusinessId && x.Status == BusinessStatus.Active, token);
                    if (!supplierActive)
                        throw new InvalidOperationException("Supplier business is not active.");

                    var outstandingUnits = await db.SupplierPurchaseOrders
                        .Where(x => x.SupplyOfferId == offer.Id &&
                            (x.Status == SupplierPurchaseOrderStatus.Submitted ||
                             x.Status == SupplierPurchaseOrderStatus.Accepted ||
                             x.Status == SupplierPurchaseOrderStatus.PartiallyReceived))
                        .SumAsync(x => (int?)(x.OrderedUnits - x.ReceivedUnits), token) ?? 0;

                    if (request.Quantity > offer.AvailableUnits - outstandingUnits)
                        throw new InvalidOperationException("Requested quantity exceeds the uncommitted supplier capacity.");

                    created = SupplierPurchaseOrder.Submit(
                        buyerId, branch.Id, offer.ProducerBusinessId, offer.Id,
                        offer.ProductId, request.Quantity, offer.UnitPrice,
                        offer.Currency, commissionRate, DateTime.UtcNow);
                    db.SupplierPurchaseOrders.Add(created);
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound(new { Error = "Verified supply offer was not found." });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            return Results.Created($"/api/b2b/purchase-orders/{created!.Id}", ToResponse(created));
        })
        .RequireAuthorization()
        .WithName("CreateSupplierPurchaseOrder")
        .WithTags("B2B Procurement");

        app.MapGet("/api/b2b/purchase-orders", async (
            Guid businessId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid businessId is required." });

            var scopedId = BusinessId.Create(businessId);
            var canManage = await authorization.HasPermissionAsync(scopedId, Permissions.Products.ManageStock, ct);
            if (!canManage)
                return Results.Forbid();

            var orders = await db.SupplierPurchaseOrders.AsNoTracking()
                .Where(x => x.BuyerBusinessId == scopedId || x.SupplierBusinessId == scopedId)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new
                {
                    x.Id, BuyerBusinessId = x.BuyerBusinessId.Value,
                    SupplierBusinessId = x.SupplierBusinessId.Value,
                    DestinationBranchId = x.DestinationBranchId.Value,
                    x.SupplyOfferId, ProductId = x.ProductId.Value,
                    x.OrderedUnits, x.ReceivedUnits, x.UnitPriceSnapshot,
                    x.Currency, x.OrderedAmount, x.ReceivedAmount,
                    x.CommissionRateSnapshot, x.PlatformCommissionAmount,
                    x.SupplierPayableAmount, x.Status, x.PaymentConfirmedAtUtc,
                    x.CreatedAtUtc, x.AcceptedAtUtc, x.CompletedAtUtc
                }).ToListAsync(ct);

            return Results.Ok(new { BusinessId = businessId, PurchaseOrders = orders });
        })
        .RequireAuthorization()
        .WithName("GetSupplierPurchaseOrders")
        .WithTags("B2B Procurement");

        app.MapPost("/api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/accept", async (
            Guid purchaseOrderId, Guid supplierBusinessId,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty || supplierBusinessId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid order and supplier business IDs are required." });
            var supplierId = BusinessId.Create(supplierBusinessId);
            if (!await authorization.HasPermissionAsync(supplierId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                x.Id == purchaseOrderId && x.SupplierBusinessId == supplierId, ct);
            if (order is null) return Results.NotFound();
            try
            {
                order.Accept(DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            return Results.Ok(ToResponse(order));
        })
        .RequireAuthorization()
        .WithName("AcceptSupplierPurchaseOrder")
        .WithTags("B2B Procurement");

        app.MapPost("/api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/reject", async (
            Guid purchaseOrderId, Guid supplierBusinessId,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty || supplierBusinessId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid order and supplier business IDs are required." });
            var supplierId = BusinessId.Create(supplierBusinessId);
            if (!await authorization.HasPermissionAsync(supplierId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                x.Id == purchaseOrderId && x.SupplierBusinessId == supplierId, ct);
            if (order is null) return Results.NotFound();
            try
            {
                order.Reject(DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            return Results.Ok(ToResponse(order));
        })
        .RequireAuthorization()
        .WithName("RejectSupplierPurchaseOrder")
        .WithTags("B2B Procurement");

        app.MapPost("/api/b2b/purchase-orders/{purchaseOrderId:guid}/receive", async (
            Guid purchaseOrderId, Guid buyerBusinessId,
            ReceiveSupplierPurchaseOrderRequest request,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty || buyerBusinessId == Guid.Empty ||
                request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.LotCode))
                return Results.BadRequest(new { Error = "Valid order, buyer, lot code and positive received quantity are required." });

            var buyerId = BusinessId.Create(buyerBusinessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            SupplierPurchaseOrder? updated = null;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                        x.Id == purchaseOrderId && x.BuyerBusinessId == buyerId, token);
                    if (order is null) throw new KeyNotFoundException();
                    var duplicateLot = await db.InventoryLots.AnyAsync(x =>
                        x.BranchId == order.DestinationBranchId && x.LotCode == request.LotCode.Trim(), token);
                    if (duplicateLot) throw new InvalidOperationException("This lot code already exists in the destination branch.");

                    order.RecordReceipt(request.Quantity, DateTime.UtcNow);
                    var inventory = await db.BranchInventories.FirstOrDefaultAsync(x =>
                        x.BranchId == order.DestinationBranchId && x.ProductId == order.ProductId && x.VariantId == null, token);
                    if (inventory is null)
                    {
                        inventory = BranchInventory.Create(order.DestinationBranchId, order.ProductId, null, request.Quantity);
                        db.BranchInventories.Add(inventory);
                    }
                    else
                    {
                        inventory.IncreaseStock(request.Quantity);
                    }

                    var lot = InventoryLot.Receive(order.DestinationBranchId, order.ProductId, null,
                        request.LotCode, DateTime.UtcNow, request.ExpiryDate, request.Quantity, request.StorageCondition);
                    db.InventoryLots.Add(lot);
                    updated = order;
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            return Results.Ok(ToResponse(updated!));
        })
        .RequireAuthorization()
        .WithName("ReceiveSupplierPurchaseOrder")
        .WithTags("B2B Procurement");

        app.MapPost("/api/b2b/purchase-orders/{purchaseOrderId:guid}/cancel", async (
            Guid purchaseOrderId, Guid businessId,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty || businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid order and business IDs are required." });
            var scopedId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                x.Id == purchaseOrderId &&
                (x.BuyerBusinessId == scopedId || x.SupplierBusinessId == scopedId), ct);
            if (order is null) return Results.NotFound();
            try
            {
                order.Cancel(DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            return Results.Ok(ToResponse(order));
        })
        .RequireAuthorization()
        .WithName("CancelSupplierPurchaseOrder")
        .WithTags("B2B Procurement");

        return app;
    }

    private static object ToResponse(SupplierPurchaseOrder x) => new
    {
        x.Id,
        BuyerBusinessId = x.BuyerBusinessId.Value,
        SupplierBusinessId = x.SupplierBusinessId.Value,
        DestinationBranchId = x.DestinationBranchId.Value,
        x.SupplyOfferId,
        ProductId = x.ProductId.Value,
        x.OrderedUnits,
        x.ReceivedUnits,
        x.OutstandingUnits,
        x.UnitPriceSnapshot,
        x.Currency,
        x.OrderedAmount,
        x.ReceivedAmount,
        x.CommissionRateSnapshot,
        x.PlatformCommissionAmount,
        x.SupplierPayableAmount,
        x.Status,
        x.PaymentConfirmedAtUtc,
        x.CreatedAtUtc,
        x.AcceptedAtUtc,
        x.CompletedAtUtc
    };
}

public sealed record CreateSupplierPurchaseOrderRequest(
    Guid BuyerBusinessId, Guid DestinationBranchId, Guid SupplyOfferId, int Quantity);

public sealed record ReceiveSupplierPurchaseOrderRequest(
    int Quantity, string LotCode, DateOnly? ExpiryDate, string? StorageCondition);

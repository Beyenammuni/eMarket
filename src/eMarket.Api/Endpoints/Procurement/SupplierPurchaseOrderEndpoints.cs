using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Procurement;
using Roles = eMarket.SharedKernel.Constants.Roles;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Procurement;

public static class SupplierPurchaseOrderEndpoints
{
    public static IEndpointRouteBuilder MapSupplierPurchaseOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/b2b/purchase-orders", async (
            CreateSupplierPurchaseOrderRequest request,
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

            var buyerId = BusinessId.Create(request.BuyerBusinessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            SupplierPurchaseOrder? created = null;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var commissionPolicy = await db.B2BCommissionPolicies.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.IsActive, token);
                    if (commissionPolicy is null)
                        throw new B2BCommissionPolicyNotConfiguredException();

                    var branch = await db.Branches.FirstOrDefaultAsync(x =>
                        x.Id.Value == request.DestinationBranchId &&
                        x.BusinessId == buyerId && x.IsActive, token);
                    if (branch is null)
                        throw new InvalidOperationException("Destination branch is not active or does not belong to the buyer.");

                    var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                        x.Id == request.SupplyOfferId && x.IsVerified && x.AvailableUnits > 0, token);
                    if (offer is null)
                        throw new KeyNotFoundException("Verified supply offer was not found.");

                    if (offer.VariantId.HasValue &&
                        !await db.Products.AnyAsync(product =>
                            product.Id == offer.ProductId &&
                            product.Variants.Any(variant =>
                                variant.Id == offer.VariantId.Value && variant.IsActive), token))
                        throw new InvalidOperationException("The variant on this supplier offer is no longer active.");

                    if (offer.ProducerBusinessId == buyerId)
                        throw new InvalidOperationException("A business cannot place a purchase order with itself.");

                    var supplierActive = await db.Businesses.AnyAsync(x =>
                        x.Id == offer.ProducerBusinessId && x.Status == BusinessStatus.Active, token);
                    if (!supplierActive)
                        throw new InvalidOperationException("Supplier business is not active.");

                    var hasBranchCoverage = await db.ProducerSupplyOfferBranchCoverages.AnyAsync(x =>
                        x.SupplyOfferId == offer.Id && x.BranchId == branch.Id && x.IsActive, token);
                    if (!hasBranchCoverage)
                        throw new InvalidOperationException("The supplier has not explicitly confirmed delivery coverage for this destination branch.");

                    var outstandingUnits = await db.SupplierPurchaseOrders
                        .Where(x => x.SupplyOfferId == offer.Id &&
                            (x.Status == SupplierPurchaseOrderStatus.Submitted ||
                             x.Status == SupplierPurchaseOrderStatus.Accepted ||
                             x.Status == SupplierPurchaseOrderStatus.PartiallyReceived))
                        .SumAsync(x => (int?)(x.OrderedUnits - x.ReceivedUnits), token) ?? 0;

                    if (offer.MinimumOrderQuantity.HasValue &&
                        request.Quantity < offer.MinimumOrderQuantity.Value)
                        throw new InvalidOperationException("Requested quantity is below the supplier minimum order quantity.");
                    if (offer.OrderMultipleUnits.HasValue &&
                        request.Quantity % offer.OrderMultipleUnits.Value != 0)
                        throw new InvalidOperationException("Requested quantity must be a multiple of the supplier order multiple.");

                    if (request.Quantity > offer.AvailableUnits - outstandingUnits)
                        throw new InvalidOperationException("Requested quantity exceeds the uncommitted supplier capacity.");

                    created = SupplierPurchaseOrder.Submit(
                        buyerId, branch.Id, offer.ProducerBusinessId, offer.Id,
                        commissionPolicy.Id, offer.ProductId, request.Quantity, offer.UnitPrice,
                        offer.Currency, commissionPolicy.Rate, DateTime.UtcNow, offer.VariantId, offer.LeadTimeDays);
                    db.SupplierPurchaseOrders.Add(created);
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (B2BCommissionPolicyNotConfiguredException)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B commission policy is not configured",
                    detail: "An administrator must configure the B2B commission rate before purchase orders can be created.");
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


        app.MapGet("/api/b2b/supply-offers", async (
            Guid businessId, Guid branchId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty || branchId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid buyer businessId and destination branchId are required." });

            var buyerId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();
            var branchIsActive = await db.Branches.AsNoTracking().AnyAsync(x =>
                x.Id.Value == branchId && x.BusinessId == buyerId && x.IsActive, ct);
            if (!branchIsActive)
                return Results.BadRequest(new { Error = "Destination branch is not active or does not belong to the buyer." });

            var offers = await (
                from offer in db.ProducerSupplyOffers.AsNoTracking()
                join supplier in db.Businesses.AsNoTracking()
                    on offer.ProducerBusinessId equals supplier.Id
                join product in db.Products.AsNoTracking()
                    on offer.ProductId equals product.Id
                where offer.IsVerified && offer.AvailableUnits > 0 &&
                    offer.ProducerBusinessId != buyerId &&
                    supplier.IsApproved && supplier.Status == BusinessStatus.Active &&
                    !product.IsDeleted &&
                    db.ProducerSupplyOfferBranchCoverages.Any(coverage =>
                        coverage.SupplyOfferId == offer.Id &&
                        coverage.BranchId.Value == branchId && coverage.IsActive)
                orderby offer.IsLocal descending, offer.UnitPrice ascending
                select new
                {
                    offer.Id,
                    SupplierBusinessId = supplier.Id.Value,
                    SupplierName = supplier.Name.Value,
                    ProductId = product.Id.Value,
                    ProductName = product.Name.Value,
                    offer.VariantId,
                    offer.AvailableUnits,
                    offer.UnitPrice,
                    offer.Currency,
                    offer.LeadTimeDays,
                    offer.MinimumOrderQuantity,
                    offer.OrderMultipleUnits,
                    offer.IsLocal,
                    offer.VerifiedAtUtc
                }).ToListAsync(ct);

            return Results.Ok(new { BuyerBusinessId = businessId, DestinationBranchId = branchId, Offers = offers });
        })
        .RequireAuthorization()
        .WithName("GetB2BSupplyOffers")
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
                    x.SupplyOfferId, x.CommissionPolicyId, ProductId = x.ProductId.Value,
                    x.VariantId,
                    x.OrderedUnits, x.ReceivedUnits, x.UnitPriceSnapshot,
                    x.Currency, x.OrderedAmount, x.ReceivedAmount,
                    x.CommissionRateSnapshot, x.PlatformCommissionAmount,
                    x.SupplierPayableAmount, Status = x.Status.ToString(), x.PaymentConfirmedAtUtc,
                    x.CreatedAtUtc, x.AcceptedAtUtc, x.CompletedAtUtc,
                    x.ExpectedArrivalAtUtc, x.SupplierCommittedArrivalAtUtc, x.EtaRevision
                }).ToListAsync(ct);

            return Results.Ok(new { BusinessId = businessId, PurchaseOrders = orders });
        })
        .RequireAuthorization()
        .WithName("GetSupplierPurchaseOrders")
        .WithTags("B2B Procurement");

        app.MapGet("/api/b2b/purchase-orders/{purchaseOrderId:guid}/receipts", async (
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

            var orderExists = await db.SupplierPurchaseOrders.AsNoTracking().AnyAsync(x =>
                x.Id == purchaseOrderId &&
                (x.BuyerBusinessId == scopedId || x.SupplierBusinessId == scopedId), ct);
            if (!orderExists) return Results.NotFound();

            var receipts = await db.SupplierPurchaseOrderReceipts.AsNoTracking()
                .Where(x => x.SupplierPurchaseOrderId == purchaseOrderId)
                .OrderBy(x => x.ReceivedAtUtc)
                .Select(x => new
                {
                    x.Id,
                    x.SupplierPurchaseOrderId,
                    x.InventoryLotId,
                    x.Quantity,
                    x.LotCode,
                    x.ExpiryDate,
                    x.StorageCondition,
                    x.ReceivedAtUtc
                }).ToListAsync(ct);

            return Results.Ok(new { PurchaseOrderId = purchaseOrderId, Receipts = receipts });
        })
        .RequireAuthorization()
        .WithName("GetSupplierPurchaseOrderReceipts")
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

        app.MapPut("/api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/eta", async (
            Guid purchaseOrderId, Guid supplierBusinessId,
            UpdateSupplierPurchaseOrderEtaRequest request,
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

            SupplierPurchaseOrder? updated = null;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                        x.Id == purchaseOrderId && x.SupplierBusinessId == supplierId, token);
                    if (order is null) throw new KeyNotFoundException();

                    var nowUtc = DateTime.UtcNow;
                    // SQL Server datetime2 values are materialized with Unspecified Kind;
                    // restore the repository's UTC convention before creating the audit record.
                    DateTime? previousEta = order.SupplierCommittedArrivalAtUtc.HasValue
                        ? DateTime.SpecifyKind(order.SupplierCommittedArrivalAtUtc.Value, DateTimeKind.Utc)
                        : null;
                    var revision = order.UpdateSupplierCommittedArrival(request.CommittedArrivalAtUtc, nowUtc);
                    db.SupplierPurchaseOrderEtaRevisions.Add(SupplierPurchaseOrderEtaRevision.Record(
                        order.Id, revision, previousEta, request.CommittedArrivalAtUtc,
                        currentUser.UserId!, request.Reason, nowUtc));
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
        .WithName("UpdateSupplierPurchaseOrderEta")
        .WithTags("B2B Procurement");

        app.MapGet("/api/b2b/purchase-orders/{purchaseOrderId:guid}/eta-history", async (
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

            var order = await db.SupplierPurchaseOrders.AsNoTracking().FirstOrDefaultAsync(x =>
                x.Id == purchaseOrderId &&
                (x.BuyerBusinessId == scopedId || x.SupplierBusinessId == scopedId), ct);
            if (order is null) return Results.NotFound();

            var revisions = await db.SupplierPurchaseOrderEtaRevisions.AsNoTracking()
                .Where(x => x.SupplierPurchaseOrderId == purchaseOrderId)
                .OrderBy(x => x.RevisionNumber)
                .Select(x => new
                {
                    x.Id,
                    x.RevisionNumber,
                    x.PreviousCommittedArrivalAtUtc,
                    x.CommittedArrivalAtUtc,
                    ChangedByUserId = x.ChangedByUserId.Value,
                    x.Reason,
                    x.ChangedAtUtc
                }).ToListAsync(ct);

            return Results.Ok(new
            {
                PurchaseOrderId = purchaseOrderId,
                order.ExpectedArrivalAtUtc,
                order.SupplierCommittedArrivalAtUtc,
                EtaRevisionHistory = revisions
            });
        })
        .RequireAuthorization()
        .WithName("GetSupplierPurchaseOrderEtaHistory")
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
            HttpContext httpContext,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty || buyerBusinessId == Guid.Empty ||
                request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.LotCode))
                return Results.BadRequest(new { Error = "Valid order, buyer, lot code and positive received quantity are required." });

            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString().Trim();
            if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 120)
                return Results.BadRequest(new { Error = "A valid Idempotency-Key header (1-120 characters) is required for receipt." });

            var buyerId = BusinessId.Create(buyerBusinessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            SupplierPurchaseOrder? updated = null;
            var idempotentReplay = false;
            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var order = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x =>
                        x.Id == purchaseOrderId && x.BuyerBusinessId == buyerId, token);
                    if (order is null) throw new KeyNotFoundException();

                    var priorReceipt = await db.SupplierPurchaseOrderReceipts.FirstOrDefaultAsync(x =>
                        x.SupplierPurchaseOrderId == purchaseOrderId &&
                        x.IdempotencyKey == idempotencyKey, token);
                    if (priorReceipt is not null)
                    {
                        if (!priorReceipt.MatchesRequest(
                            request.Quantity, request.LotCode, request.ExpiryDate, request.StorageCondition))
                            throw new InvalidOperationException("This Idempotency-Key was already used with a different receipt payload.");
                        updated = order;
                        idempotentReplay = true;
                        return;
                    }

                    var duplicateLot = await db.InventoryLots.AnyAsync(x =>
                        x.BranchId == order.DestinationBranchId && x.LotCode == request.LotCode.Trim(), token);
                    if (duplicateLot) throw new InvalidOperationException("This lot code already exists in the destination branch.");

                    var nowUtc = DateTime.UtcNow;
                    var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                        x.Id == order.SupplyOfferId, token);
                    if (offer is null)
                        throw new InvalidOperationException("The supplier offer linked to this order no longer exists.");
                    offer.FulfillUnits(request.Quantity, nowUtc);
                    order.RecordReceipt(request.Quantity, nowUtc);
                    var inventory = await db.BranchInventories.FirstOrDefaultAsync(x =>
                        x.BranchId == order.DestinationBranchId && x.ProductId == order.ProductId && x.VariantId == order.VariantId, token);
                    if (inventory is null)
                    {
                        inventory = BranchInventory.Create(order.DestinationBranchId, order.ProductId, order.VariantId, request.Quantity);
                        db.BranchInventories.Add(inventory);
                    }
                    else
                    {
                        inventory.IncreaseStock(request.Quantity);
                    }

                    var lot = InventoryLot.Receive(order.DestinationBranchId, order.ProductId, order.VariantId,
                        request.LotCode, nowUtc, request.ExpiryDate, request.Quantity, request.StorageCondition,
                        order.UnitPriceSnapshot, order.Currency);
                    db.InventoryLots.Add(lot);
                    db.SupplierPurchaseOrderReceipts.Add(SupplierPurchaseOrderReceipt.Record(
                        order.Id, lot.Id, idempotencyKey, request.Quantity, request.LotCode,
                        request.ExpiryDate, request.StorageCondition, nowUtc));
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

            if (idempotentReplay)
                httpContext.Response.Headers["Idempotent-Replay"] = "true";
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


        app.MapGet("/api/seller/b2b/procurement/analytics", async (
            Guid businessId, ICurrentUser currentUser,
            IBusinessAuthorization authorization,
            ISellerPlanFeatureService planFeatures,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid businessId is required." });

            var scopedId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();
            if (!await planFeatures.HasFeatureAsync(businessId,
                SellerPlanFeatureCodes.Procurement.AdvancedAnalytics, ct))
                return Results.Json(new
                {
                    Error = "This report requires Pazora Pro.",
                    RequiredFeature = SellerPlanFeatureCodes.Procurement.AdvancedAnalytics
                }, statusCode: StatusCodes.Status402PaymentRequired);

            var orders = db.SupplierPurchaseOrders.AsNoTracking()
                .Where(x => x.BuyerBusinessId == scopedId);
            var totalOrders = await orders.CountAsync(ct);
            var openOrders = await orders.CountAsync(x =>
                x.Status == SupplierPurchaseOrderStatus.Submitted ||
                x.Status == SupplierPurchaseOrderStatus.Accepted ||
                x.Status == SupplierPurchaseOrderStatus.PartiallyReceived, ct);
            var completedOrders = await orders.CountAsync(x =>
                x.Status == SupplierPurchaseOrderStatus.Received, ct);
            var cancelledOrders = await orders.CountAsync(x =>
                x.Status == SupplierPurchaseOrderStatus.Cancelled ||
                x.Status == SupplierPurchaseOrderStatus.Rejected, ct);

            var financials = await orders
                .GroupBy(x => x.Currency)
                .Select(g => new
                {
                    Currency = g.Key,
                    OrderedValue = g.Sum(x => x.OrderedAmount),
                    ReceivedSpend = g.Sum(x => x.ReceivedAmount),
                    CalculatedPlatformCommission = g.Sum(x => x.PlatformCommissionAmount),
                    SupplierPayable = g.Sum(x => x.SupplierPayableAmount)
                }).ToListAsync(ct);

            var supplierSpend = await orders
                .GroupBy(x => new { x.SupplierBusinessId, x.Currency })
                .Select(g => new
                {
                    SupplierBusinessId = g.Key.SupplierBusinessId.Value,
                    Currency = g.Key.Currency,
                    OrderCount = g.Count(),
                    ReceivedSpend = g.Sum(x => x.ReceivedAmount)
                }).OrderByDescending(x => x.ReceivedSpend).Take(10).ToListAsync(ct);

            var supplierIds = supplierSpend.Select(x => x.SupplierBusinessId).Distinct().ToList();
            var supplierNames = new Dictionary<Guid, string>();

            foreach (var supplierId in supplierIds)
            {
                var supplier = await db.Businesses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == BusinessId.Create(supplierId), ct);

                if (supplier is not null)
                    supplierNames[supplierId] = supplier.Name.Value;
            }
            var topSuppliers = supplierSpend.Select(x => new
            {
                x.SupplierBusinessId,
                SupplierName = supplierNames.GetValueOrDefault(x.SupplierBusinessId, "Unknown supplier"),
                x.Currency,
                x.OrderCount,
                x.ReceivedSpend
            }).ToList();

            return Results.Ok(new
            {
                BusinessId = businessId,
                GeneratedAtUtc = DateTime.UtcNow,
                Summary = new { TotalPurchaseOrders = totalOrders, OpenPurchaseOrders = openOrders,
                    CompletedPurchaseOrders = completedOrders, CancelledOrRejectedPurchaseOrders = cancelledOrders },
                FinancialsByCurrency = financials,
                TopSuppliers = topSuppliers
            });
        })
        .RequireAuthorization()
        .WithName("GetProProcurementAnalytics")
        .WithTags("B2B Procurement", "Pazora Pro");


        app.MapGet("/api/seller/b2b/procurement/supplier-reliability", async (
            Guid businessId, int? lookbackDays,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            ISellerPlanFeatureService planFeatures,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid buyer businessId is required." });

            var days = lookbackDays ?? 365;
            if (days is < 30 or > 730)
                return Results.BadRequest(new { Error = "lookbackDays must be between 30 and 730." });

            var buyerId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(buyerId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();
            if (!await planFeatures.HasFeatureAsync(businessId,
                SellerPlanFeatureCodes.Procurement.AdvancedAnalytics, ct))
                return Results.Json(new
                {
                    Error = "Supplier reliability analytics requires Pazora Pro.",
                    RequiredFeature = SellerPlanFeatureCodes.Procurement.AdvancedAnalytics
                }, statusCode: StatusCodes.Status402PaymentRequired);

            var fromUtc = DateTime.UtcNow.AddDays(-days);
            var completedOrders = await db.SupplierPurchaseOrders.AsNoTracking()
                .Where(x => x.BuyerBusinessId == buyerId &&
                    x.Status == SupplierPurchaseOrderStatus.Received &&
                    x.CompletedAtUtc.HasValue && x.CreatedAtUtc >= fromUtc)
                .Select(x => new
                {
                    x.Id,
                    SupplierBusinessId = x.SupplierBusinessId.Value,
                    x.CompletedAtUtc
                }).ToListAsync(ct);

            var orderIds = completedOrders.Select(x => x.Id).ToArray();
            var firstCommitments = await db.SupplierPurchaseOrderEtaRevisions.AsNoTracking()
                .Where(x => orderIds.Contains(x.SupplierPurchaseOrderId) && x.RevisionNumber == 1)
                .Select(x => new { x.SupplierPurchaseOrderId, x.CommittedArrivalAtUtc })
                .ToListAsync(ct);
            var firstEtaByOrder = firstCommitments.ToDictionary(
                x => x.SupplierPurchaseOrderId, x => x.CommittedArrivalAtUtc);

            var supplierIds = completedOrders.Select(x => x.SupplierBusinessId).Distinct().ToArray();
            var supplierNames = supplierIds.Length == 0
                ? new Dictionary<Guid, string>()
                : await db.Businesses.AsNoTracking()
                    .Where(x => supplierIds.Contains(x.Id.Value))
                    .Select(x => new { Id = x.Id.Value, Name = x.Name.Value })
                    .ToDictionaryAsync(x => x.Id, x => x.Name, ct);

            var supplierMetrics = completedOrders.GroupBy(x => x.SupplierBusinessId)
                .Select(group =>
                {
                    var evaluated = group
                        .Where(order => firstEtaByOrder.ContainsKey(order.Id))
                        .Select(order => (order.CompletedAtUtc!.Value - firstEtaByOrder[order.Id]).TotalHours)
                        .ToArray();
                    var evaluatedCount = evaluated.Length;
                    var onTimeCount = evaluated.Count(delta => delta <= 0d);
                    return new
                    {
                        SupplierBusinessId = group.Key,
                        SupplierName = supplierNames.GetValueOrDefault(group.Key, "Unknown supplier"),
                        CompletedOrders = group.Count(),
                        OrdersWithInitialCommittedEta = evaluatedCount,
                        EtaCoverageRate = group.Count() == 0 ? 0m :
                            decimal.Round(evaluatedCount * 100m / group.Count(), 2),
                        OnTimeCompletionRate = evaluatedCount == 0 ? (decimal?)null :
                            decimal.Round(onTimeCount * 100m / evaluatedCount, 2),
                        AverageCompletionDeltaHours = evaluatedCount == 0 ? (double?)null :
                            Math.Round(evaluated.Average(), 2),
                        AverageLatenessHours = evaluatedCount == 0 ? (double?)null :
                            Math.Round(evaluated.Average(delta => Math.Max(0d, delta)), 2),
                        SampleSufficient = evaluatedCount >= 3,
                        EvidenceStatus = evaluatedCount >= 3 ? "ObservedSample" : "InsufficientHistory"
                    };
                })
                .OrderByDescending(x => x.CompletedOrders)
                .ToList();

            return Results.Ok(new
            {
                BusinessId = businessId,
                LookbackDays = days,
                GeneratedAtUtc = DateTime.UtcNow,
                MetricsUseFirstSupplierEtaCommitment = true,
                SupplierReliability = supplierMetrics
            });
        })
        .RequireAuthorization()
        .WithName("GetSupplierReliabilityMetrics")
        .WithTags("B2B Procurement", "Pazora Pro");

        app.MapGet("/api/admin/marketplace/b2b-commission-policy", async (
            ICurrentUser currentUser, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
                return Results.Forbid();

            var policy = await db.B2BCommissionPolicies.AsNoTracking()
                .Where(x => x.IsActive)
                .Select(x => new { x.Id, x.Rate, x.EffectiveFromUtc, x.CreatedAtUtc, CreatedByUserId = x.CreatedByUserId.Value })
                .FirstOrDefaultAsync(ct);
            return policy is null ? Results.NotFound(new { Error = "B2B commission policy has not been configured." }) : Results.Ok(policy);
        })
        .RequireAuthorization()
        .WithName("GetB2BCommissionPolicy")
        .WithTags("Marketplace Revenue");

        app.MapPut("/api/admin/marketplace/b2b-commission-policy", async (
            UpdateB2BCommissionPolicyRequest request,
            ICurrentUser currentUser, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
                return Results.Forbid();
            if (request.Rate < 0 || request.Rate > 100)
                return Results.BadRequest(new { Error = "B2B commission rate must be between 0 and 100." });

            B2BCommissionPolicy? created = null;
            var nowUtc = DateTime.UtcNow;
            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var current = await db.B2BCommissionPolicies
                    .FirstOrDefaultAsync(x => x.IsActive, token);
                if (current is not null)
                {
                    current.Deactivate(nowUtc);
                    await db.SaveChangesAsync(token);
                }

                created = B2BCommissionPolicy.Create(request.Rate, currentUser.UserId.Value, nowUtc);
                db.B2BCommissionPolicies.Add(created);
                await db.SaveChangesAsync(token);
            }, ct);

            return Results.Ok(new
            {
                created!.Id,
                created.Rate,
                created.EffectiveFromUtc,
                created.CreatedAtUtc,
                CreatedByUserId = created.CreatedByUserId.Value
            });
        })
        .RequireAuthorization()
        .WithName("UpdateB2BCommissionPolicy")
        .WithTags("Marketplace Revenue");

        return app;
    }

    private sealed class B2BCommissionPolicyNotConfiguredException : Exception { }

    private static object ToResponse(SupplierPurchaseOrder x) => new
    {
        x.Id,
        BuyerBusinessId = x.BuyerBusinessId.Value,
        SupplierBusinessId = x.SupplierBusinessId.Value,
        DestinationBranchId = x.DestinationBranchId.Value,
        x.SupplyOfferId,
        x.CommissionPolicyId,
        ProductId = x.ProductId.Value,
        x.VariantId,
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
        Status = x.Status.ToString(),
        x.PaymentConfirmedAtUtc,
        x.CreatedAtUtc,
        x.AcceptedAtUtc,
        x.CompletedAtUtc,
        x.ExpectedArrivalAtUtc,
        x.SupplierCommittedArrivalAtUtc,
        x.EtaRevision
    };
}

public sealed record CreateSupplierPurchaseOrderRequest(
    Guid BuyerBusinessId, Guid DestinationBranchId, Guid SupplyOfferId, int Quantity);

public sealed record ReceiveSupplierPurchaseOrderRequest(
    int Quantity, string LotCode, DateOnly? ExpiryDate, string? StorageCondition);

public sealed record UpdateB2BCommissionPolicyRequest(decimal Rate);

public sealed record UpdateSupplierPurchaseOrderEtaRequest(DateTime CommittedArrivalAtUtc, string? Reason);

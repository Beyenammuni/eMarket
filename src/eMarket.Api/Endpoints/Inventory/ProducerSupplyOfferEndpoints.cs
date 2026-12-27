using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using Roles = eMarket.SharedKernel.Constants.Roles;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Inventory;

public static class ProducerSupplyOfferEndpoints
{
    public static IEndpointRouteBuilder MapProducerSupplyOfferEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/seller/producers/offers", async (
            CreateProducerSupplyOfferRequest request, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (request.BusinessId == Guid.Empty || request.ProductId == Guid.Empty || request.VariantId == Guid.Empty ||
                request.AvailableUnits <= 0 || request.LeadTimeDays < 0 ||
                request.MinimumOrderQuantity is <= 0 || request.OrderMultipleUnits is <= 0)
                return Results.BadRequest(new { Error = "Business/product IDs, positive capacity and non-negative lead time are required." });

            var businessId = BusinessId.Create(request.BusinessId);
            if (!await authorization.HasPermissionAsync(businessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var product = await db.Products.Include(x => x.Variants).FirstOrDefaultAsync(x =>
                x.Id.Value == request.ProductId && x.BusinessId == businessId && !x.IsDeleted, ct);
            if (product is null)
                return Results.BadRequest(new { Error = "The producer product does not belong to this business." });

            var variant = request.VariantId.HasValue
                ? product.Variants.FirstOrDefault(x => x.Id == request.VariantId.Value && x.IsActive)
                : null;
            if (request.VariantId.HasValue && variant is null)
                return Results.BadRequest(new { Error = "The selected active variant does not belong to this product." });
            var offerPrice = variant?.Price ?? product.Price.Amount;
            if (offerPrice <= 0m)
                return Results.BadRequest(new { Error = "The product or variant must have a positive supplier offer price." });

            var existing = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                x.ProducerBusinessId == businessId && x.ProductId == product.Id && x.VariantId == request.VariantId, ct);
            if (existing is not null)
                return Results.Conflict(new { Error = "A supply offer already exists for this producer and product. Update its capacity instead of creating a duplicate." });

            var offer = ProducerSupplyOffer.Create(businessId, product.Id,
                request.AvailableUnits, offerPrice, product.Price.Currency.ToString(),
                request.LeadTimeDays, DateTime.UtcNow,
                request.MinimumOrderQuantity, request.OrderMultipleUnits, request.VariantId);
            db.ProducerSupplyOffers.Add(offer);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/seller/producers/offers/{offer.Id}",
                new { offer.Id, ProductId = offer.ProductId.Value, offer.VariantId, offer.AvailableUnits,
                    offer.UnitPrice, offer.Currency, offer.LeadTimeDays,
                    offer.MinimumOrderQuantity, offer.OrderMultipleUnits,
                    offer.IsVerified, Message = "Offer saved as pending verification. It will not be used for procurement until an administrator verifies it." });
        })
        .RequireAuthorization()
        .WithName("CreateProducerSupplyOffer")
        .WithTags("Producer Supply");

        app.MapPost("/api/admin/producers/offers/{offerId:guid}/verify", async (
            Guid offerId, VerifyProducerSupplyOfferRequest request,
            ICurrentUser currentUser, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
                return Results.Forbid();
            if (offerId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid offer ID is required." });

            var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x => x.Id == offerId, ct);
            if (offer is null)
                return Results.NotFound();
            offer.Verify(request.IsLocal, DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { offer.Id, offer.IsVerified, offer.IsLocal, offer.VerifiedAtUtc });
        })
        .RequireAuthorization()
        .WithName("VerifyProducerSupplyOffer")
        .WithTags("Producer Supply");

        app.MapPut("/api/seller/producers/offers/{offerId:guid}/branch-coverage", async (
            Guid offerId, SetProducerSupplyOfferBranchCoverageRequest request,
            ICurrentUser currentUser, IBusinessAuthorization authorization,
            IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (offerId == Guid.Empty || request.BusinessId == Guid.Empty || request.BranchId == Guid.Empty)
                return Results.BadRequest(new { Error = "Valid offer, supplier business and destination branch IDs are required." });

            var supplierBusinessId = BusinessId.Create(request.BusinessId);
            if (!await authorization.HasPermissionAsync(supplierBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var offer = await db.ProducerSupplyOffers.FirstOrDefaultAsync(x =>
                x.Id == offerId && x.ProducerBusinessId == supplierBusinessId, ct);
            if (offer is null) return Results.NotFound();

            var branch = await db.Branches.FirstOrDefaultAsync(x =>
                x.Id.Value == request.BranchId && x.IsActive, ct);
            if (branch is null)
                return Results.BadRequest(new { Error = "The destination branch does not exist or is inactive." });
            var buyerBusinessActive = await db.Businesses.AnyAsync(x =>
                x.Id == branch.BusinessId && x.IsApproved && x.Status == BusinessStatus.Active, ct);
            if (!buyerBusinessActive)
                return Results.BadRequest(new { Error = "The destination branch owner is not an approved active business." });
            if (branch.BusinessId == supplierBusinessId)
                return Results.Conflict(new { Error = "A supplier offer cannot declare its own business branch as a buyer destination." });

            var coverage = await db.ProducerSupplyOfferBranchCoverages.FirstOrDefaultAsync(x =>
                x.SupplyOfferId == offerId && x.BranchId == branch.Id, ct);
            if (coverage is null && request.IsServiceable)
            {
                coverage = ProducerSupplyOfferBranchCoverage.Create(offerId, branch.Id, DateTime.UtcNow);
                db.ProducerSupplyOfferBranchCoverages.Add(coverage);
            }
            else if (coverage is not null)
            {
                coverage.SetServiceable(request.IsServiceable, DateTime.UtcNow);
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new
            {
                OfferId = offerId,
                BranchId = request.BranchId,
                IsServiceable = request.IsServiceable,
                Message = request.IsServiceable
                    ? "Branch delivery coverage explicitly confirmed."
                    : "Branch delivery coverage disabled."
            });
        })
        .RequireAuthorization()
        .WithName("SetProducerSupplyOfferBranchCoverage")
        .WithTags("Producer Supply");

        app.MapGet("/api/seller/producers/offers", async (
            Guid businessId, ICurrentUser currentUser,
            IBusinessAuthorization authorization, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (businessId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid businessId is required." });
            var scopedBusinessId = BusinessId.Create(businessId);
            if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();

            var offerEntities = await db.ProducerSupplyOffers
       .AsNoTracking()
       .Where(x => x.ProducerBusinessId == scopedBusinessId)
       .ToListAsync(ct);

            var offerIds = offerEntities.Select(x => x.Id).ToArray();
            var coverageRows = await db.ProducerSupplyOfferBranchCoverages.AsNoTracking()
                .Where(x => offerIds.Contains(x.SupplyOfferId) && x.IsActive)
                .Select(x => new { x.SupplyOfferId, BranchId = x.BranchId.Value })
                .ToListAsync(ct);
            var coverageByOffer = coverageRows.GroupBy(x => x.SupplyOfferId)
                .ToDictionary(group => group.Key, group => group.Select(x => x.BranchId).ToArray());

            var offers = offerEntities
                .OrderBy(x => x.ProductId.Value)
                .Select(x => new
                {
                    x.Id,
                    ProductId = x.ProductId.Value,
                    x.VariantId,
                    x.AvailableUnits,
                    x.UnitPrice,
                    x.Currency,
                    x.LeadTimeDays,
                    x.MinimumOrderQuantity,
                    x.OrderMultipleUnits,
                    x.IsLocal,
                    ServiceableBranchIds = coverageByOffer.GetValueOrDefault(x.Id) ?? Array.Empty<Guid>(),
                    x.IsVerified,
                    x.VerifiedAtUtc,
                    x.CreatedAtUtc,
                    x.UpdatedAtUtc
                })
                .ToList();
            return Results.Ok(new { BusinessId = businessId, Offers = offers });
        })
        .RequireAuthorization()
        .WithName("GetProducerSupplyOffers")
        .WithTags("Producer Supply");

        return app;
    }
}

public sealed record CreateProducerSupplyOfferRequest(Guid BusinessId, Guid ProductId, int AvailableUnits, int LeadTimeDays, int? MinimumOrderQuantity = null, int? OrderMultipleUnits = null, Guid? VariantId = null);
public sealed record VerifyProducerSupplyOfferRequest(bool IsLocal);
public sealed record SetProducerSupplyOfferBranchCoverageRequest(Guid BusinessId, Guid BranchId, bool IsServiceable);

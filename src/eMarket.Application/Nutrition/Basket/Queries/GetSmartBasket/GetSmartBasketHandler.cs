using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;

internal sealed class GetSmartBasketHandler(
    ICurrentUser currentUser,
    ICartRepository carts,
    IProductRepository products,
    IBusinessRepository businesses,
    IIdentityDbContext identity,
    NutritionBasketCalculator calculator,
    AllergenSafetyEvaluator allergens,
    DietaryCompatibilityEvaluator dietary)
    : IRequestHandler<GetSmartBasketQuery, Result<SmartBasketResponse>>
{
    public async Task<Result<SmartBasketResponse>> Handle(
        GetSmartBasketQuery request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Result<SmartBasketResponse>.Failure(
                new Error("Basket.User.Required", "Customer authentication is required."));
        }

        var healthProfile = await identity.CustomerHealthProfiles
            .AsNoTracking()
            .Where(x => x.HasActiveConsent)
            .Include(x => x.Allergies)
            .FirstOrDefaultAsync(x => x.Id == currentUser.UserId, cancellationToken);

        // Personal health data must not be evaluated unless the customer has
        // explicitly granted active consent. Nutrition totals remain available.
        if (healthProfile is not { HasActiveConsent: true })
        {
            healthProfile = null;
        }

        var cart = await carts.GetActiveByUserAsync(
            currentUser.UserId,
            cancellationToken);

        if (cart is null)
        {
            return Result<SmartBasketResponse>.Failure(
                new Error("Basket.Empty", "Active basket was not found."));
        }

        var nutritionLines = new List<NutritionBasketLine>();
        var safetyLines = new List<SmartBasketSafetyItem>();
        var availabilityCandidates = new List<(Guid BusinessId, Guid ProductId, string ProductName, Guid? VariantId, int Quantity)>();
        var personalAnalysisRequiresConsent = healthProfile is null;
        var foodBusinessCache = new Dictionary<Guid, string?>();

        foreach (var item in cart.Items)
        {
            var product = await products.GetByIdAsync(
                item.ProductId,
                cancellationToken);

            if (product is null)
            {
                continue;
            }

            if (!foodBusinessCache.TryGetValue(product.BusinessId.Value, out var businessType))
            {
                var business = await businesses.GetByIdAsync(
                    product.BusinessId,
                    cancellationToken);

                businessType = business?.Type.Name;
                foodBusinessCache[product.BusinessId.Value] = businessType;
            }

            // Products without a nutrition profile cannot be reliably identified
            // as food in a mixed supermarket catalog, so they are excluded.
            if (!FoodBusinessTypePolicy.IsFoodProduct(
                    product,
                    businessType))
            {
                continue;
            }

            nutritionLines.Add(new(product, item.Quantity.Value));
            availabilityCandidates.Add((
                product.BusinessId.Value,
                product.Id.Value,
                product.Name.Value,
                item.VariantId,
                item.Quantity.Value));

            if (healthProfile is not null)
            {
                var allergen = allergens.Evaluate(product, healthProfile);
                var compatible = dietary.Evaluate(product, healthProfile);

                safetyLines.Add(new(
                    product.Id.Value,
                    product.Name.Value,
                    allergen.Status.ToString(),
                    allergen.Conflicts.Select(x => x.Allergen.ToString()).ToArray(),
                    string.Join(", ", compatible.Preferences.Select(
                        x => $"{x.Preference}: {x.Status}"))));
            }
        }

        // Item-level availability is retained for display, but fulfillment is
        // evaluated per business against each active branch as a complete group.
        // A cart may contain several businesses; no single cart-wide branch is assumed.
        var availability = new List<SmartBasketAvailabilityItem>();
        var businessFulfillment = new List<SmartBasketBusinessFulfillment>();

        foreach (var businessGroup in availabilityCandidates.GroupBy(item => item.BusinessId))
        {
            var candidates = businessGroup
                .GroupBy(item => (item.ProductId, item.VariantId))
                .Select(group => group.First())
                .ToArray();
            var business = await businesses.GetWithBranchesAsync(
                new eMarket.Domain.Businesses.BusinessId(businessGroup.Key),
                cancellationToken);
            var activeBranches = business?.Branches.Where(branch => branch.IsActive).ToArray()
                ?? [];

            var branchInventories = new List<SmartBasketBranchInventory>();
            foreach (var branch in activeBranches)
            {
                var branchStock = await products.GetStockAvailabilityAsync(
                    candidates.Select(item => new eMarket.Domain.Catalog.Products.ProductId(item.ProductId)).ToArray(),
                    branch.Id.Value,
                    cancellationToken);
                branchInventories.Add(new(
                    branch.Id.Value,
                    branchStock));
            }

            foreach (var candidate in candidates)
            {
                var itemStock = branchInventories
                    .SelectMany(branch => branch.Stock)
                    .ToArray();
                availability.Add(new(
                    candidate.ProductId,
                    candidate.ProductName,
                    candidate.VariantId,
                    SmartBasketAvailabilityEvaluator.Evaluate(
                        candidate.ProductId,
                        candidate.VariantId,
                        itemStock)));
            }

            var fulfillment = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
                businessGroup.Select(item => new SmartBasketFulfillmentRequirement(
                    item.ProductId,
                    item.VariantId,
                    item.Quantity)),
                branchInventories);
            businessFulfillment.Add(new(
                businessGroup.Key,
                business?.Name.Value ?? "Mağaza",
                fulfillment.Status,
                fulfillment.EligibleBranchCount));
        }

        return Result<SmartBasketResponse>.Success(
            new(
                calculator.Calculate(nutritionLines),
                safetyLines,
                availability,
                businessFulfillment,
                "PerBusinessCommonActiveBranch (fulfillment compatibility is evaluated within each business; final branch selection remains at checkout).",
                nutritionLines.Count > 0,
                personalAnalysisRequiresConsent));
    }
}

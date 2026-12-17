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
        var foodBusinessCache = new Dictionary<Guid, bool>();

        foreach (var item in cart.Items)
        {
            var product = await products.GetByIdAsync(
                item.ProductId,
                cancellationToken);

            if (product is null)
            {
                continue;
            }

            if (!foodBusinessCache.TryGetValue(product.BusinessId.Value, out var isFoodBusiness))
            {
                var business = await businesses.GetByIdAsync(
                    product.BusinessId,
                    cancellationToken);

                isFoodBusiness = business is not null &&
                                 FoodBusinessTypePolicy.IsFoodBusiness(business.Type.Name);
                foodBusinessCache[product.BusinessId.Value] = isFoodBusiness;
            }

            // Products without a nutrition profile cannot be reliably identified
            // as food in a mixed supermarket catalog, so they are excluded.
            if (!FoodBusinessTypePolicy.IsFoodProduct(
                    product,
                    isFoodBusiness))
            {
                continue;
            }

            nutritionLines.Add(new(product, item.Quantity.Value));

            var allergen = healthProfile is null
                ? null
                : allergens.Evaluate(product, healthProfile);
            var compatible = healthProfile is null
                ? null
                : dietary.Evaluate(product, healthProfile);

            safetyLines.Add(new(
                product.Id.Value,
                product.Name.Value,
                allergen?.Status.ToString() ?? "Personal analysis requires active consent",
                allergen?.Conflicts.Select(x => x.Allergen.ToString()).ToArray() ?? [],
                compatible is null
                    ? "Personal analysis requires active consent"
                    : string.Join(", ", compatible.Preferences.Select(
                        x => $"{x.Preference}: {x.Status}"))));
        }

        return Result<SmartBasketResponse>.Success(
            new(
                calculator.Calculate(nutritionLines),
                safetyLines,
                nutritionLines.Count > 0));
    }
}

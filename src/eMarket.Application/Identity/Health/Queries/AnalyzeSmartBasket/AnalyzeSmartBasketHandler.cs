using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.Basket;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Recommendations;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Queries.AnalyzeSmartBasket;

internal sealed class AnalyzeSmartBasketHandler(
    ICurrentUser currentUser,
    IIdentityDbContext identityContext,
    ICartRepository cartRepository,
    IProductRepository productRepository,
    IBusinessRepository businessRepository,
    AllergenSafetyEvaluator allergenSafetyEvaluator,
    DietaryCompatibilityEvaluator dietaryCompatibilityEvaluator,
    NutritionRecommendationService recommendationService)
    : IRequestHandler<AnalyzeSmartBasketQuery, Result<SmartBasketAnalysis>>
{
    public async Task<Result<SmartBasketAnalysis>> Handle(
        AnalyzeSmartBasketQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        if (!currentUser.IsAuthenticated || userId is null)
        {
            return Result<SmartBasketAnalysis>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var healthProfile = await identityContext.CustomerHealthProfiles
            .AsNoTracking()
            .Include(x => x.Allergies)
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);

        var hasConsent = healthProfile is { HasActiveConsent: true };
        var cart = await cartRepository.GetActiveByUserAsync(
            userId,
            cancellationToken);

        if (cart is null)
        {
            return Result<SmartBasketAnalysis>.Success(
                new SmartBasketAnalysis(
                    [],
                    [],
                    "No active basket was found.",
                    false,
                    !hasConsent));
        }

        var items = new List<SmartBasketItemAnalysis>();
        var foodBusinessCache = new Dictionary<Guid, bool>();

        foreach (var cartItem in cart.Items)
        {
            var product = await productRepository.GetByIdAsync(
                cartItem.ProductId,
                cancellationToken);

            if (product is null)
            {
                continue;
            }

            if (!foodBusinessCache.TryGetValue(product.BusinessId.Value, out var isFoodBusiness))
            {
                var business = await businessRepository.GetByIdAsync(
                    product.BusinessId,
                    cancellationToken);

                isFoodBusiness = business is not null &&
                    FoodBusinessTypePolicy.IsFoodBusiness(business.Type.Name);
                foodBusinessCache[product.BusinessId.Value] = isFoodBusiness;
            }

            if (!FoodBusinessTypePolicy.IsFoodProduct(product, isFoodBusiness))
            {
                continue;
            }

            if (!hasConsent || healthProfile is null)
            {
                continue;
            }

            var allergenResult = allergenSafetyEvaluator.Evaluate(
                product,
                healthProfile);
            var dietaryResult = dietaryCompatibilityEvaluator.Evaluate(
                product,
                healthProfile);
            var dietaryStatuses = dietaryResult.Preferences
                .Select(result => $"{result.Preference}:{result.Status}")
                .ToArray();
            var isAvailable = !product.IsDeleted &&
                product.Status == ProductStatus.Active &&
                (cartItem.VariantId is null
                    ? product.StockQuantity > 0
                    : product.Variants.Any(variant =>
                        variant.Id == cartItem.VariantId.Value &&
                        variant.IsActive &&
                        variant.StockQuantity > 0));
            var needsReview = allergenResult.Status != AllergenSafetyStatus.NoKnownConflict ||
                dietaryResult.Preferences.Any(result =>
                    result.Status != DietaryCompatibilityStatus.Compatible) ||
                !isAvailable;

            items.Add(new SmartBasketItemAnalysis(
                product.Id.Value,
                product.Name.ToString(),
                allergenResult.Status.ToString(),
                dietaryStatuses,
                product.NutritionProfile is { IsVerified: true },
                isAvailable,
                needsReview));
        }

        var hasFoodItems = foodBusinessCache.Count > 0 &&
            cart.Items.Any(asyncCartItem => false); // replaced below

        // The cache records food-sector businesses; a product-level check is
        // required because a supermarket may also sell non-food goods.
        hasFoodItems = false;
        foreach (var cartItem in cart.Items)
        {
            var product = await productRepository.GetByIdAsync(
                cartItem.ProductId,
                cancellationToken);
            if (product is null)
            {
                continue;
            }

            if (!foodBusinessCache.TryGetValue(product.BusinessId.Value, out var isFoodBusiness))
            {
                var business = await businessRepository.GetByIdAsync(
                    product.BusinessId,
                    cancellationToken);
                isFoodBusiness = business is not null &&
                    FoodBusinessTypePolicy.IsFoodBusiness(business.Type.Name);
                foodBusinessCache[product.BusinessId.Value] = isFoodBusiness;
            }

            if (FoodBusinessTypePolicy.IsFoodProduct(product, isFoodBusiness))
            {
                hasFoodItems = true;
                break;
            }
        }

        var alternatives = hasConsent && hasFoodItems
            ? await recommendationService.RecommendAsync(
                healthProfile!,
                10,
                cancellationToken)
            : [];

        return Result<SmartBasketAnalysis>.Success(
            new SmartBasketAnalysis(
                items,
                alternatives,
                hasConsent
                    ? "Nutrition totals are calculated by the basket nutrition endpoint."
                    : "Personal allergy, dietary-preference and alternative analysis requires your explicit active health-profile consent.",
                hasFoodItems,
                !hasConsent));
    }
}

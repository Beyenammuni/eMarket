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
            .Where(x => x.HasActiveConsent)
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
        var foodBusinessCache = new Dictionary<Guid, string?>();
        var hasFoodItems = false;

        foreach (var cartItem in cart.Items)
        {
            var product = await productRepository.GetByIdAsync(
                cartItem.ProductId,
                cancellationToken);

            if (product is null)
            {
                continue;
            }

            if (!foodBusinessCache.TryGetValue(product.BusinessId.Value, out var businessType))
            {
                var business = await businessRepository.GetByIdAsync(
                    product.BusinessId,
                    cancellationToken);

                businessType = business?.Type.Name;
                foodBusinessCache[product.BusinessId.Value] = businessType;
            }

            if (!FoodBusinessTypePolicy.IsFoodProduct(product, businessType))
            {
                continue;
            }

            hasFoodItems = true;

            // Never evaluate personal health data or generate personal alternatives
            // until the customer has explicitly granted active consent.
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
            var stockAvailability = await productRepository.GetStockAvailabilityAsync(
                [product.Id], cancellationToken: cancellationToken);
            var isAvailable = !product.IsDeleted &&
                product.Status == ProductStatus.Active &&
                stockAvailability.Any(stock =>
                    stock.VariantId == cartItem.VariantId &&
                    stock.AvailableQuantity > 0) &&
                (!cartItem.VariantId.HasValue ||
                    product.Variants.Any(variant =>
                        variant.Id == cartItem.VariantId.Value && variant.IsActive));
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

        IReadOnlyCollection<NutritionRecommendation> alternatives =
            Array.Empty<NutritionRecommendation>();

        if (hasConsent && hasFoodItems && healthProfile is not null)
        {
            var recommendations = await recommendationService.RecommendAsync(
                healthProfile,
                take: 20,
                cancellationToken: cancellationToken);

            var foodAlternativeIds = new HashSet<Guid>();
            foreach (var recommendation in recommendations)
            {
                var alternative = await productRepository.GetByIdAsync(
                    eMarket.Domain.Catalog.Products.ProductId.Create(recommendation.ProductId),
                    cancellationToken);

                if (alternative is null)
                {
                    continue;
                }

                if (!foodBusinessCache.TryGetValue(alternative.BusinessId.Value, out var alternativeBusinessType))
                {
                    var business = await businessRepository.GetByIdAsync(
                        alternative.BusinessId,
                        cancellationToken);

                    alternativeBusinessType = business?.Type.Name;
                    foodBusinessCache[alternative.BusinessId.Value] = alternativeBusinessType;
                }

                if (FoodBusinessTypePolicy.IsFoodProduct(alternative, alternativeBusinessType))
                {
                    foodAlternativeIds.Add(recommendation.ProductId);
                }
            }

            alternatives = recommendations
                .Where(recommendation => foodAlternativeIds.Contains(recommendation.ProductId))
                .Take(10)
                .ToArray();
        }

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

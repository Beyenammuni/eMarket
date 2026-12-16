using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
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
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);

        if (healthProfile is null)
        {
            return Result<SmartBasketAnalysis>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        if (!healthProfile.HasActiveConsent)
        {
            return Result<SmartBasketAnalysis>.Failure(
                CustomerHealthProfileErrors.ConsentRequired);
        }

        var cart = await cartRepository.GetActiveByUserAsync(
            userId,
            cancellationToken);

        if (cart is null)
        {
            return Result<SmartBasketAnalysis>.Success(
                new SmartBasketAnalysis(
                    [],
                    [],
                    "Nutrition totals are not calculated because cart quantities are item counts, while product values use a per-100g or per-100ml basis."));
        }

        var items = new List<SmartBasketItemAnalysis>();
        foreach (var cartItem in cart.Items)
        {
            var product = await productRepository.GetByIdAsync(
                cartItem.ProductId,
                cancellationToken);

            if (product is null)
            {
                items.Add(new SmartBasketItemAnalysis(
                    cartItem.ProductId.Value,
                    "Unavailable product",
                    AllergenSafetyStatus.InsufficientInformation.ToString(),
                    [],
                    false,
                    false,
                    true));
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

        var alternatives = await recommendationService.RecommendAsync(
            healthProfile,
            10,
            cancellationToken);

        return Result<SmartBasketAnalysis>.Success(
            new SmartBasketAnalysis(
                items,
                alternatives,
                "Nutrition totals are not calculated because cart quantities are item counts, while product values use a per-100g or per-100ml basis."));
    }
}

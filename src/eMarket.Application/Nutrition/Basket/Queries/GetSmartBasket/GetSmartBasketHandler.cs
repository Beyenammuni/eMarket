using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;
namespace eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;
internal sealed class GetSmartBasketHandler(ICurrentUser currentUser, ICartRepository carts, IProductRepository products, IIdentityDbContext identity, NutritionBasketCalculator calculator, AllergenSafetyEvaluator allergens, DietaryCompatibilityEvaluator dietary) : IRequestHandler<GetSmartBasketQuery, Result<SmartBasketResponse>>
{
    public async Task<Result<SmartBasketResponse>> Handle(GetSmartBasketQuery request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Result<SmartBasketResponse>.Failure(new Error("Basket.User.Required", "Customer authentication is required."));
        var profile = await identity.CustomerHealthProfiles.AsNoTracking().Include(x => x.Allergies).Include(x => x.DietaryPreferences).FirstOrDefaultAsync(x => x.Id == currentUser.UserId, cancellationToken);
        var cart = await carts.GetActiveByUserAsync(currentUser.UserId, cancellationToken);
        if (cart is null) return Result<SmartBasketResponse>.Failure(new Error("Basket.Empty", "Active basket was not found."));
        var nutritionLines = new List<NutritionBasketLine>();
        var safetyLines = new List<SmartBasketSafetyItem>();
        foreach (var item in cart.Items)
        {
            var product = await products.GetByIdAsync(item.ProductId, cancellationToken);
            if (product is null) continue;
            nutritionLines.Add(new(product, item.Quantity.Value));
            var allergen = profile is null ? null : allergens.Evaluate(product, profile);
            var compatible = profile is null ? null : dietary.Evaluate(product, profile);
            safetyLines.Add(new(product.Id.Value, product.Name.Value, allergen?.Status.ToString() ?? "Health profile unavailable", allergen?.Conflicts.Select(x => x.Allergen.ToString()).ToArray() ?? [], compatible is null ? "Health profile unavailable" : string.Join(", ", compatible.Preferences.Select(x => $"{x.Preference}: {x.Status}"))));
        }
        return Result<SmartBasketResponse>.Success(new(calculator.Calculate(nutritionLines), safetyLines));
    }
}

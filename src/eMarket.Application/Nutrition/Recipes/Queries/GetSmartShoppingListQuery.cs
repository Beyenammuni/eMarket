using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Recipes;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Common;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Nutrition.Recipes.Queries;

using AppDietaryStatus = eMarket.Application.Nutrition.DietaryCompatibility.DietaryCompatibilityStatus;

public sealed record GetSmartShoppingListQuery(Guid PlanId, Guid? BusinessId = null, Guid? BranchId = null) : IRequest<Result<SmartShoppingList>>;
public sealed record ShoppingListLine(
    string Ingredient,
    decimal Quantity,
    string Unit,
    Guid? ProductId,
    string? ProductName,
    Guid? BusinessId,
    int? PackagesRequired,
    int? AvailablePackages,
    decimal? UnitPrice,
    Currency? Currency,
    IReadOnlyList<ShoppingAlternative> Alternatives,
    string? ResolutionNote);
public sealed record ShoppingAlternative(
    Guid ProductId,
    Guid BusinessId,
    string Name,
    int? AvailablePackages,
    int? PackagesRequired,
    decimal UnitPrice,
    Currency Currency,
    string MatchReason);
public sealed record ShoppingCost(Currency Currency, decimal Amount);
public sealed record SmartShoppingList(
    Guid PlanId,
    Guid? SelectedBusinessId,
    Guid? SelectedBranchId,
    IReadOnlyList<ShoppingListLine> Items,
    IReadOnlyList<string> UnresolvedItems,
    IReadOnlyList<ShoppingCost> EstimatedTotals,
    bool IsCostComplete,
    string? CostLimitation,
    bool BusinessSelectionRequired,
    bool BranchSelectionRequired);

internal sealed class GetSmartShoppingListHandler(
    ICurrentUser user,
    IRecipeRepository recipes,
    IProductRepository products,
    IBusinessDbContext businessContext,
    IIdentityDbContext health,
    AllergenSafetyEvaluator allergens,
    DietaryCompatibilityEvaluator dietary)
    : IRequestHandler<GetSmartShoppingListQuery, Result<SmartShoppingList>>
{
    public async Task<Result<SmartShoppingList>> Handle(GetSmartShoppingListQuery q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null)
            return Result<SmartShoppingList>.Failure(new Error("MealPlan.User.Required", "Customer authentication is required."));

        var plan = await recipes.GetPlanAsync(q.PlanId, user.UserId.Value, ct);
        if (plan is null)
            return Result<SmartShoppingList>.Failure(new Error("MealPlan.NotFound", "Meal plan not found."));

        var profile = await health.CustomerHealthProfiles.AsNoTracking()
            .Include(x => x.Allergies)
            .Include(x => x.DietaryPreferences)
            .FirstOrDefaultAsync(x => x.Id == user.UserId, ct);
        if (profile is null || !profile.HasActiveConsent)
            return Result<SmartShoppingList>.Failure(new Error("MealPlan.Consent.Required", "Active health profile consent is required."));
        if (q.BranchId.HasValue && !q.BusinessId.HasValue)
            return Result<SmartShoppingList>.Failure(new Error("ShoppingList.Business.Required", "Select a business together with its branch."));
        if (q.BranchId.HasValue)
        {
            var branchExists = await businessContext.Branches.AnyAsync(x =>
                x.Id == new BranchId(q.BranchId.Value) && x.BusinessId == new BusinessId(q.BusinessId!.Value) && x.IsActive, ct);
            if (!branchExists)
                return Result<SmartShoppingList>.Failure(new Error("ShoppingList.Branch.Invalid", "The selected branch is not active for this business."));
        }

        var groups = new Dictionary<string, (string Name, decimal Quantity, MeasurementUnit Unit, Guid? ProductId)>();
        foreach (var entry in plan.Entries)
        {
            var recipe = await recipes.GetRecipeAsync(entry.RecipeId, user.UserId.Value, ct);
            if (recipe is null) continue;
            foreach (var ingredient in recipe.Ingredients)
            {
                var key = ingredient.ProductId?.Value.ToString() ?? $"{Normalize(ingredient.Name)}|{ingredient.Unit}";
                var requiredQuantity = ingredient.Quantity * entry.Servings / recipe.Servings;
                if (groups.TryGetValue(key, out var current))
                    groups[key] = (current.Name, current.Quantity + requiredQuantity, current.Unit, current.ProductId);
                else
                    groups[key] = (ingredient.Name, requiredQuantity, ingredient.Unit, ingredient.ProductId?.Value);
            }
        }

        var lines = new List<ShoppingListLine>();
        var unresolved = new List<string>();
        var costByCurrency = new Dictionary<Currency, decimal>();
        var costComplete = true;
        foreach (var item in groups.Values)
        {
            var linked = item.ProductId is null
                ? null
                : await products.GetByIdAsync(ProductId.Create(item.ProductId.Value), ct);
            if (!IsPurchasableMatch(linked, item.Unit, profile) ||
                (q.BusinessId.HasValue && linked!.BusinessId.Value != q.BusinessId.Value)) linked = null;

            var candidates = new List<Product>();
            if (linked is not null)
                candidates.Add(linked);
            else
            {
                // Name equality is an explicit, conservative match. Broader semantic matching needs
                // ingredient taxonomy and verified ingredient composition, which this catalog lacks.
                var found = await products.SearchShoppingProductsAsync(new ShoppingProductSearchCriteria(
                    SearchTerm: item.Name,
                    BusinessId: q.BusinessId is null ? null : new eMarket.Domain.Businesses.BusinessId(q.BusinessId.Value),
                    InStockOnly: false,
                    SortBy: "price",
                    PageSize: 100), ct);
                candidates.AddRange(found.Items.Where(p =>
                    string.Equals(Normalize(p.Name.Value), Normalize(item.Name), StringComparison.Ordinal) &&
                    IsPurchasableMatch(p, item.Unit, profile)));
            }

            var branchStock = new Dictionary<Guid, int>();
            if (q.BranchId.HasValue && candidates.Count > 0)
            {
                var ids = candidates.Select(x => x.Id).ToArray();
                branchStock = (await businessContext.BranchInventories.AsNoTracking()
                    .Where(x => x.BranchId == new BranchId(q.BranchId.Value) &&
                                ids.Contains(x.ProductId) &&
                                x.VariantId == null)
                    .Select(x => new
                    {
                        ProductId = x.ProductId.Value,
                        AvailableQuantity = x.Quantity - x.ReservedQuantity
                    })
                    .ToListAsync(ct))
                    .ToDictionary(x => x.ProductId, x => x.AvailableQuantity);
            }

            var alternatives = new List<ShoppingAlternative>();
            Product? selected = null;
            int? packageCount = null;
            foreach (var candidate in candidates.DistinctBy(x => x.Id))
            {
                var count = SmartShoppingPackageCalculator.Calculate(item.Quantity, item.Unit, candidate.Package);
                if (count is null) continue;
                var alternative = new ShoppingAlternative(candidate.Id.Value, candidate.BusinessId.Value,
                    candidate.Name.Value, q.BranchId.HasValue ? branchStock.GetValueOrDefault(candidate.Id.Value) : null,
                    count, candidate.Price.Amount, candidate.Price.Currency,
                    linked is not null ? "Recipe ingredient is explicitly linked to this catalog product." : "Normalized ingredient and product names match exactly; units are compatible.");
                alternatives.Add(alternative);
                if (q.BranchId.HasValue && selected is null && count <= branchStock.GetValueOrDefault(candidate.Id.Value))
                {
                    selected = candidate;
                    packageCount = count;
                }
            }

            var note = selected is not null
                ? "Package count uses declared net contents and any recorded edible fraction, plus the selected branch's available inventory; customer confirmation is still required."
                : alternatives.Count > 0
                    ? q.BranchId.HasValue
                        ? "Matching product exists, but the selected branch lacks enough available packages."
                        : "Matching product exists; choose a branch to verify available stock."
                    : "No safe exact product match with a compatible declared package unit was found.";

            if (selected is null)
            {
                costComplete = false;
                if (q.BusinessId.HasValue || alternatives.Count == 0) unresolved.Add(item.Name);
                lines.Add(new(item.Name, item.Quantity, item.Unit.ToString(), null, null, null, null, null,
                    null, null, alternatives, note));
                continue;
            }

            costByCurrency[selected.Price.Currency] = costByCurrency.GetValueOrDefault(selected.Price.Currency) +
                selected.Price.Amount * packageCount!.Value;
            lines.Add(new(item.Name, item.Quantity, item.Unit.ToString(), selected.Id.Value,
                selected.Name.Value, selected.BusinessId.Value, packageCount, branchStock.GetValueOrDefault(selected.Id.Value), selected.Price.Amount,
                selected.Price.Currency, alternatives.Where(x => x.ProductId != selected.Id.Value).ToArray(), note));
        }

        var totals = costByCurrency.OrderBy(x => x.Key).Select(x => new ShoppingCost(x.Key, x.Value)).ToArray();
        var limitation = costComplete
            ? (totals.Length > 1 ? "Totals are separated by currency; no exchange rate is applied." : null)
            : "Total excludes unresolved items; review each line before purchase.";
        var businessSelectionRequired = !q.BusinessId.HasValue && lines.Any(x => x.Alternatives.Count > 0);
        var branchSelectionRequired = q.BusinessId.HasValue && !q.BranchId.HasValue && lines.Any(x => x.Alternatives.Count > 0);
        if (businessSelectionRequired) limitation = "Choose a single business and branch before using totals; checkout supports one business per order.";
        else if (branchSelectionRequired) limitation = "Choose a branch to verify stock and calculate a complete purchasable total.";
        return Result<SmartShoppingList>.Success(new(plan.Id, q.BusinessId, q.BranchId, lines, unresolved, totals,
            costComplete && !businessSelectionRequired && !branchSelectionRequired, limitation,
            businessSelectionRequired, branchSelectionRequired));
    }

    private bool IsPurchasableMatch(Product? product, MeasurementUnit unit, eMarket.Domain.Identity.Health.CustomerHealthProfile profile)
    {
        if (product is null || product.IsDeleted || product.Status != ProductStatus.Active ||
            !SmartShoppingPackageCalculator.IsUnitCompatible(unit, product.Package)) return false;

        return allergens.Evaluate(product, profile).Status == AllergenSafetyStatus.NoKnownConflict &&
            dietary.Evaluate(product, profile).Preferences.All(x => x.Status == AppDietaryStatus.Compatible);
    }

    private static string Normalize(string name) => string.Join(' ', name.Trim().ToUpperInvariant()
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

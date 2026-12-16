using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Common;
using eMarket.Domain.Identity.Health;

using ApplicationDietaryStatus =
    eMarket.Application.Nutrition.DietaryCompatibility.DietaryCompatibilityStatus;

namespace eMarket.Application.Nutrition.Recommendations;

public sealed class NutritionRecommendationEngine(
    AllergenSafetyEvaluator allergenSafetyEvaluator,
    DietaryCompatibilityEvaluator dietaryCompatibilityEvaluator)
{
    public IReadOnlyCollection<NutritionRecommendation> Recommend(
        IEnumerable<Product> products,
        CustomerHealthProfile healthProfile,
        int take = 20)
    {
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(healthProfile);

        if (!healthProfile.HasActiveConsent)
            throw new InvalidOperationException(
                "Active consent is required for nutrition recommendations.");

        var candidates = products
            .Where(product =>
                !product.IsDeleted &&
                product.Status == ProductStatus.Active &&
                product.StockQuantity > 0)
            .Where(product => product.NutritionProfile is { IsVerified: true })
            .Select(product => CreateCandidate(product, healthProfile))
            .Where(candidate => candidate is not null)
            .Select(candidate => candidate!)
            .OrderByDescending(candidate => candidate.AvailableGoalCount)
            .ThenBy(candidate => candidate.Product.Price.Amount)
            .ThenBy(candidate => candidate.Product.Id.Value)
            .Take(Math.Clamp(take, 1, 50))
            .Select(candidate => new NutritionRecommendation(
                candidate.Product.Id.Value,
                candidate.Product.Name.ToString(),
                candidate.Product.Price.Amount,
                candidate.Product.Price.Currency,
                candidate.Product.NutritionProfile!.DataSource,
                candidate.Product.NutritionProfile.MeasurementBasis,
                healthProfile.NutritionGoals.Count > 0 &&
                candidate.AvailableGoalCount == healthProfile.NutritionGoals.Count,
                candidate.Reasons))
            .ToArray();

        return candidates;
    }

    private Candidate? CreateCandidate(
        Product product,
        CustomerHealthProfile healthProfile)
    {
        var allergenResult = allergenSafetyEvaluator.Evaluate(
            product,
            healthProfile);

        if (allergenResult.Status != AllergenSafetyStatus.NoKnownConflict)
            return null;

        var dietaryResult = dietaryCompatibilityEvaluator.Evaluate(
            product,
            healthProfile);

        if (dietaryResult.Preferences.Any(result =>
                result.Status != ApplicationDietaryStatus.Compatible))
        {
            return null;
        }

        var profile = product.NutritionProfile!;
        var availableGoalCount = healthProfile.NutritionGoals
            .Count(goal => HasRelevantValue(goal, profile));

        var reasons = new List<string>
        {
            $"Nutrition data is verified and sourced from {profile.DataSource}.",
            "Allergen information is complete or reports no known allergens."
        };

        if (healthProfile.DietaryPreferences.Count > 0)
        {
            reasons.Add("Recorded dietary preferences are supported by product classifications.");
        }

        if (healthProfile.NutritionGoals.Count > 0)
        {
            reasons.Add(
                $"Nutrition values are available for {availableGoalCount} of {healthProfile.NutritionGoals.Count} selected goals; this does not establish that the product meets those goals.");
        }

        return new Candidate(product, availableGoalCount, reasons);
    }

    private static bool HasRelevantValue(
        NutritionGoal goal,
        ProductNutritionProfile profile)
        => goal switch
        {
            NutritionGoal.ManageCalorieIntake => profile.EnergyKcal is not null,
            NutritionGoal.IncreaseProtein => profile.Protein is not null,
            NutritionGoal.IncreaseFiber => profile.Fiber is not null,
            NutritionGoal.ReduceAddedSugar => profile.AddedSugars is not null,
            NutritionGoal.ReduceSodium => profile.SodiumMg is not null,
            NutritionGoal.BalancedNutrition =>
                profile.Protein is not null &&
                profile.Carbohydrates is not null &&
                profile.Fat is not null &&
                profile.Fiber is not null,
            _ => false
        };

    private sealed record Candidate(
        Product Product,
        int AvailableGoalCount,
        IReadOnlyCollection<string> Reasons);
}

public sealed record NutritionRecommendation(
    Guid ProductId,
    string ProductName,
    decimal Price,
    Currency Currency,
    string DataSource,
    NutritionMeasurementBasis MeasurementBasis,
    bool HasDataForAllGoals,
    IReadOnlyCollection<string> Reasons);

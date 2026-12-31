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
        int take = 20,
        IReadOnlySet<Guid>? availableProductIds = null)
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
                (availableProductIds is null
                    ? product.StockQuantity > 0
                    : availableProductIds.Contains(product.Id.Value)))
            .Where(product => product.NutritionProfile is { IsVerified: true })
            .Select(product => CreateCandidate(product, healthProfile))
            .Where(candidate => candidate is not null)
            .Select(candidate => candidate!)
            .ToArray();

        var rankedCandidates = ScoreCandidates(candidates, healthProfile);

        return rankedCandidates
            .OrderBy(candidate => candidate.Product.NutritionProfile!.MeasurementBasis)
            .ThenByDescending(candidate => candidate.GoalScore ?? -1m)
            .ThenByDescending(candidate => candidate.AvailableGoalCount)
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
                candidate.Reasons,
                candidate.GoalAssessments,
                candidate.GoalScore))
            .ToArray();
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
                $"Nutrition values are available for {availableGoalCount} of {healthProfile.NutritionGoals.Count} selected goals; data availability alone does not establish suitability.");
        }

        return new Candidate(product, availableGoalCount, reasons);
    }

    private static IReadOnlyCollection<Candidate> ScoreCandidates(
        IReadOnlyCollection<Candidate> candidates,
        CustomerHealthProfile healthProfile)
    {
        var scored = new List<Candidate>(candidates.Count);

        foreach (var cohort in candidates.GroupBy(
                     candidate => candidate.Product.NutritionProfile!.MeasurementBasis))
        {
            var cohortCandidates = cohort.ToArray();
            var scoreableGoals = healthProfile.NutritionGoals
                .Where(IsDirectionallyScorable)
                .Distinct()
                .Where(goal => cohortCandidates.Any(candidate =>
                    GetGoalValue(goal, candidate.Product.NutritionProfile!) is not null))
                .ToArray();

            foreach (var candidate in cohortCandidates)
            {
                var assessments = new List<NutritionGoalAssessment>();

                foreach (var goal in scoreableGoals)
                {
                    var value = GetGoalValue(
                        goal,
                        candidate.Product.NutritionProfile!);

                    if (value is null)
                        continue;

                    var cohortValues = cohortCandidates
                        .Select(item => GetGoalValue(
                            goal,
                            item.Product.NutritionProfile!))
                        .Where(item => item.HasValue)
                        .Select(item => item!.Value)
                        .ToArray();

                    var percentile = CalculateRelativePercentile(
                        value.Value,
                        cohortValues,
                        IsHigherBetter(goal));

                    assessments.Add(new NutritionGoalAssessment(
                        goal,
                        value.Value,
                        percentile,
                        candidate.Product.NutritionProfile!.MeasurementBasis,
                        IsHigherBetter(goal) ? "Higher is preferred" : "Lower is preferred"));
                }

                decimal? goalScore = null;
                var reasons = candidate.Reasons.ToList();

                if (scoreableGoals.Length > 0 && assessments.Count > 0)
                {
                    var averageRelativeScore = assessments.Average(item => item.RelativePercentile);
                    var coverage = (decimal)assessments.Count / scoreableGoals.Length;
                    goalScore = decimal.Round(
                        averageRelativeScore * coverage,
                        2,
                        MidpointRounding.AwayFromZero);

                    reasons.Add(
                        $"Relative nutrition-goal score: {goalScore.Value}/100 among the current verified candidates measured {candidate.Product.NutritionProfile!.MeasurementBasis}; this is a comparative ranking, not a clinical suitability score.");

                    if (assessments.Count < scoreableGoals.Length)
                    {
                        reasons.Add(
                            $"The score was reduced because verified values are missing for {scoreableGoals.Length - assessments.Count} scoreable goal(s).");
                    }
                }
                else if (healthProfile.NutritionGoals.Count > 0)
                {
                    reasons.Add(
                        "No quantitative score was assigned: the selected goals require an explicit personal target or a separately validated scoring method.");
                }

                scored.Add(candidate with
                {
                    GoalScore = goalScore,
                    GoalAssessments = assessments,
                    Reasons = reasons
                });
            }
        }

        return scored;
    }

    private static decimal CalculateRelativePercentile(
        decimal value,
        IReadOnlyCollection<decimal> cohortValues,
        bool higherIsBetter)
    {
        if (cohortValues.Count <= 1)
            return 50m;

        var lowerCount = cohortValues.Count(item => item < value);
        var equalCount = cohortValues.Count(item => item == value);
        var averageRank = lowerCount + ((equalCount - 1) / 2m);
        var percentile = averageRank / (cohortValues.Count - 1) * 100m;

        return decimal.Round(
            higherIsBetter ? percentile : 100m - percentile,
            2,
            MidpointRounding.AwayFromZero);
    }

    private static bool IsDirectionallyScorable(NutritionGoal goal)
        => goal is NutritionGoal.IncreaseProtein
            or NutritionGoal.IncreaseFiber
            or NutritionGoal.ReduceAddedSugar
            or NutritionGoal.ReduceSodium;

    private static bool IsHigherBetter(NutritionGoal goal)
        => goal is NutritionGoal.IncreaseProtein or NutritionGoal.IncreaseFiber;

    private static decimal? GetGoalValue(
        NutritionGoal goal,
        ProductNutritionProfile profile)
        => goal switch
        {
            NutritionGoal.IncreaseProtein => profile.Protein,
            NutritionGoal.IncreaseFiber => profile.Fiber,
            NutritionGoal.ReduceAddedSugar => profile.AddedSugars,
            NutritionGoal.ReduceSodium => profile.SodiumMg,
            _ => null
        };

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
        IReadOnlyCollection<string> Reasons)
    {
        public decimal? GoalScore { get; init; }
        public IReadOnlyCollection<NutritionGoalAssessment> GoalAssessments { get; init; } = [];
    }
}

public sealed record NutritionGoalAssessment(
    NutritionGoal Goal,
    decimal NutrientValue,
    decimal RelativePercentile,
    NutritionMeasurementBasis MeasurementBasis,
    string RankingDirection);

public sealed record NutritionRecommendation(
    Guid ProductId,
    string ProductName,
    decimal Price,
    Currency Currency,
    string DataSource,
    NutritionMeasurementBasis MeasurementBasis,
    bool HasDataForAllGoals,
    IReadOnlyCollection<string> Reasons,
    IReadOnlyCollection<NutritionGoalAssessment> GoalAssessments,
    decimal? GoalScore = null);

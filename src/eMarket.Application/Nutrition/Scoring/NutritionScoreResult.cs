
namespace eMarket.Application.Nutrition.Scoring;

public sealed record NutritionScoreResult(
    bool IsEvaluable,
    decimal? Score,
    string? NutriScoreGrade,
    string AlgorithmVersion,
    string ProductCategory,
    IReadOnlyCollection<string> Reasons,
    IReadOnlyCollection<string> MissingData);

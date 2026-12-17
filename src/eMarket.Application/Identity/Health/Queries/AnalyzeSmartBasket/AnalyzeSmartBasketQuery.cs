using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Queries.AnalyzeSmartBasket;

public sealed record AnalyzeSmartBasketQuery
    : IRequest<Result<SmartBasketAnalysis>>;

public sealed record SmartBasketAnalysis(
    IReadOnlyCollection<SmartBasketItemAnalysis> Items,
    IReadOnlyCollection<eMarket.Application.Nutrition.Recommendations.NutritionRecommendation> SafeAlternatives,
    string NutritionTotalsNote,
    bool HasFoodItems,
    bool PersonalAnalysisRequiresConsent);

public sealed record SmartBasketItemAnalysis(
    Guid ProductId,
    string ProductName,
    string AllergenStatus,
    IReadOnlyCollection<string> DietaryStatuses,
    bool IsNutritionDataVerified,
    bool IsAvailable,
    bool NeedsReview);

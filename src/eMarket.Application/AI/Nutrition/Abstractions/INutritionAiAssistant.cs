using eMarket.Application.Nutrition.Services;

namespace eMarket.Application.AI.Nutrition.Abstractions;

public interface INutritionAiAssistant
{
    Task<NutritionAiAssistantResult> AskAsync(
        NutritionAiAssistantRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record NutritionAiAssistantRequest(
    string Message);

public sealed record NutritionAiAssistantResult(
    string Answer,
    string Provider,
    string Model,
    IReadOnlyCollection<NutritionProductSearchResult>? Products = null);

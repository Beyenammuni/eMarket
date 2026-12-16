using System.Text.Json;
using eMarket.Application.AI.Abstractions;
using eMarket.Application.AI.Nutrition.Models;

namespace eMarket.Application.AI.Nutrition.Services;

public sealed class NutritionAiIntentParser(IAiProvider aiProvider)
{
    private const string SystemInstruction = """
    You are a strict product-search intent parser for Pazora.

    Your only task is to classify the user's message and extract
    explicit product-search criteria.

    Do not answer the user's question.
    Do not invent product facts, nutrition values, or search criteria.

    Return only valid JSON using this exact structure:
    {
      "isProductSearch": false,
      "searchTerm": null,
      "category": null,
      "minProtein": null,
      "maxSugar": null,
      "maxSalt": null,
      "measurementBasis": null,
      "rankingPreference": "None"
    }

    Allowed category values:
    GeneralFood, Beverage, Cheese, RedMeat,
    FatsAndOils, NutsAndSeeds, Other.

    Allowed measurementBasis values:
    Per100Grams, Per100Milliliters.

    Allowed rankingPreference values:
    None, HighestProtein, LowestSugar, LowestSalt, LowestEnergy.

    Classification rules:
    - Product discovery or product filtering requests are product searches.
    - General nutrition education questions are not product searches.
    - Questions asking which Pazora products contain a nutrient
      are product searches.
    - Questions asking about a specific product's nutrition are product searches.
    - Do not classify a general educational question as a product search
      unless the user asks for Pazora products.

    Extraction rules:
    - Use null for criteria not explicitly requested.
    - Never guess measurementBasis.
    - Never invent nutrition thresholds.
    - Never convert units.
    - Set rankingPreference to HighestProtein when the user asks for the
      highest-protein option. Use LowestSugar, LowestSalt, or LowestEnergy
      for explicit requests for the least sugar, salt, or calories.
    - Use None when the user does not explicitly ask to rank by one of these.
    - Numeric values must be non-negative numbers.
    - searchTerm must identify the requested product or ingredient.
    - If the user asks for products rich in protein without specifying
      a threshold, leave minProtein null.
    - Return JSON only, without Markdown or explanations.
    """;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<NutritionAiSearchIntent?> ParseAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var response = await aiProvider.GenerateAsync(
            new AiCompletionRequest(
                SystemInstruction,
                message),
            cancellationToken);

        var json = ExtractJson(response.Content);

        ParsedIntent? parsed;

        try
        {
            parsed = JsonSerializer.Deserialize<ParsedIntent>(
                json,
                JsonOptions);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(
                "The AI returned an invalid product search intent.");
        }

        if (parsed is null || !parsed.IsProductSearch)
            return null;

        ValidateNonNegative(parsed.MinProtein, nameof(parsed.MinProtein));
        ValidateNonNegative(parsed.MaxSugar, nameof(parsed.MaxSugar));
        ValidateNonNegative(parsed.MaxSalt, nameof(parsed.MaxSalt));

        var searchTerm = string.IsNullOrWhiteSpace(parsed.SearchTerm)
            ? null
            : parsed.SearchTerm.Trim();

        if (searchTerm?.Length > 100)
        {
            throw new InvalidOperationException(
                "The AI returned a search term that is too long.");
        }

        var category = ParseEnum<
            eMarket.Domain.Catalog.Products.Nutrition.NutritionProductCategory>(
                parsed.Category);

        var measurementBasis = ParseEnum<
            eMarket.Domain.Catalog.Products.Nutrition.NutritionMeasurementBasis>(
                parsed.MeasurementBasis);

        var rankingPreference = ParseEnum<NutritionRankingPreference>(
            parsed.RankingPreference) ?? NutritionRankingPreference.None;

        return new NutritionAiSearchIntent(
            searchTerm,
            category,
            parsed.MinProtein,
            parsed.MaxSugar,
            parsed.MaxSalt,
            measurementBasis,
            rankingPreference);
    }
    private static string ExtractJson(string content)
    {
        var json = content.Trim();

        if (json.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = json.IndexOf('\n');

            if (firstNewLine >= 0)
                json = json[(firstNewLine + 1)..];

            var lastFence = json.LastIndexOf("```", StringComparison.Ordinal);

            if (lastFence >= 0)
                json = json[..lastFence];
        }

        return json.Trim();
    }

    private static TEnum? ParseEnum<TEnum>(string? value)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (!Enum.TryParse<TEnum>(value, true, out var result) ||
            !Enum.IsDefined(result))
        {
            throw new InvalidOperationException(
                $"The AI returned an invalid {typeof(TEnum).Name} value.");
        }

        return result;
    }

    private static void ValidateNonNegative(
     decimal? value,
     string fieldName)
    {
        if (value is null)
            return;

        if (value < 0 || value > 1000)
        {
            throw new InvalidOperationException(
                $"The AI returned an invalid value for {fieldName}.");
        }
    }

    private sealed record ParsedIntent(
        bool IsProductSearch,
        string? SearchTerm,
        string? Category,
        decimal? MinProtein,
        decimal? MaxSugar,
        decimal? MaxSalt,
        string? MeasurementBasis,
        string? RankingPreference = null);
}

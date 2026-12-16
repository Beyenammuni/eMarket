
using System.Text.Json;
using eMarket.Application.AI.Abstractions;
using eMarket.Application.AI.Shopping.Models;
using eMarket.Domain.Common;

namespace eMarket.Application.AI.Shopping.Services;

public sealed class ShoppingAiIntentParser(IAiProvider aiProvider)
{
    private const string SystemInstruction = """
    You are a strict product-shopping intent parser for Pazora.

    Your only task is to classify the user's message and extract
    explicit product-search criteria.

    Do not answer the user's question.
    Do not invent products, prices, availability, categories, or currencies.

    Return only valid JSON using this exact structure:
    {
      "isProductSearch": false,
      "searchTerm": null,
      "categoryName": null,
      "minPrice": null,
      "maxPrice": null,
      "currency": null,
      "inStockOnly": true,
      "sortBy": null,
      "sortDescending": false
    }

    Allowed currency values:
    TRY, USD, EUR, GBP, SAR, AED, JOD, EGP.

    Allowed sortBy values:
    price, stock, createdat.

    Classification rules:
    - Product discovery and product filtering requests are product searches.
    - Product comparison requests are product searches.
    - Requests for shopping recommendations based on the Pazora catalog
      are product searches.
    - General questions unrelated to finding products are not product searches.
    - Do not invent a category or product name.

    Extraction rules:
    - Use null for criteria not explicitly requested.
    - searchTerm must identify the requested product or ingredient.
    - categoryName should be a short category description when explicit.
    - Extract minimum and maximum prices only when explicitly stated.
    - Currency must be explicitly identified by the user.
    - Do not convert currencies or units.
    - Numeric prices must be non-negative.
    - Set sortBy to price when the user asks for cheapest or most expensive.
    - Set sortDescending to true when the user asks for the most expensive.
    - Set sortDescending to false when the user asks for the cheapest.
    - Set sortBy to stock when the user explicitly asks for products
      with the highest stock.
    - Set inStockOnly to true by default.
    - Set inStockOnly to false only when the user explicitly asks
      to include out-of-stock products.
    - Never infer stock availability from the user's message.

    Return JSON only, without Markdown or explanations.
    """;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<ShoppingAiSearchIntent?> ParseAsync(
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
                "The AI returned an invalid shopping search intent.");
        }

        if (parsed is null || !parsed.IsProductSearch)
            return null;

        ValidatePrice(parsed.MinPrice, nameof(parsed.MinPrice));
        ValidatePrice(parsed.MaxPrice, nameof(parsed.MaxPrice));

        if (parsed.MinPrice.HasValue &&
            parsed.MaxPrice.HasValue &&
            parsed.MinPrice > parsed.MaxPrice)
        {
            throw new InvalidOperationException(
                "The AI returned an invalid price range.");
        }

        var searchTerm = string.IsNullOrWhiteSpace(parsed.SearchTerm)
            ? null
            : parsed.SearchTerm.Trim();

        if (searchTerm?.Length > 100)
        {
            throw new InvalidOperationException(
                "The AI returned a search term that is too long.");
        }

        var categoryName = string.IsNullOrWhiteSpace(parsed.CategoryName)
            ? null
            : parsed.CategoryName.Trim();

        if (categoryName?.Length > 100)
        {
            throw new InvalidOperationException(
                "The AI returned a category name that is too long.");
        }

        var currency = ParseEnum<Currency>(parsed.Currency);

        if ((parsed.MinPrice.HasValue || parsed.MaxPrice.HasValue) &&
            currency is null)
        {
            throw new InvalidOperationException(
                "Currency is required when filtering by price.");
        }

        var sortBy = NormalizeSortBy(parsed.SortBy);

        return new ShoppingAiSearchIntent(
            SearchTerm: searchTerm,
            CategoryName: categoryName,
            MinPrice: parsed.MinPrice,
            MaxPrice: parsed.MaxPrice,
            Currency: currency,
            InStockOnly: parsed.InStockOnly,
            SortBy: sortBy,
            SortDescending: parsed.SortDescending);
    }

    private static string ExtractJson(string content)
    {
        var json = content.Trim();

        if (json.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = json.IndexOf('\n');

            if (firstNewLine >= 0)
                json = json[(firstNewLine + 1)..];

            var lastFence = json.LastIndexOf(
                "```",
                StringComparison.Ordinal);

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

    private static string? NormalizeSortBy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim().ToLowerInvariant();

        return normalized switch
        {
            "price" => "price",
            "stock" => "stock",
            "createdat" => "createdat",
            _ => throw new InvalidOperationException(
                "The AI returned an invalid sort field.")
        };
    }

    private static void ValidatePrice(
        decimal? value,
        string fieldName)
    {
        if (value is null)
            return;

        if (value < 0 || value > 1_000_000_000)
        {
            throw new InvalidOperationException(
                $"The AI returned an invalid value for {fieldName}.");
        }
    }

    private sealed record ParsedIntent(
        bool IsProductSearch,
        string? SearchTerm,
        string? CategoryName,
        decimal? MinPrice,
        decimal? MaxPrice,
        string? Currency,
        bool InStockOnly = true,
        string? SortBy = null,
        bool SortDescending = false);
}

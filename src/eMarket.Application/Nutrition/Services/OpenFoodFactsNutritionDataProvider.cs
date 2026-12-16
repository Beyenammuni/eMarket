
using System.Globalization;
using System.Text.Json;
using eMarket.Application.Common.Interfaces.Nutrition;
using eMarket.Domain.Catalog.Products.Nutrition;
using Microsoft.Extensions.Logging;

namespace eMarket.Application.Nutrition.Services;

public sealed class OpenFoodFactsNutritionDataProvider(
    HttpClient httpClient,
    ILogger<OpenFoodFactsNutritionDataProvider> logger) : INutritionDataProvider
{
    private const string Source = "Open Food Facts";
    private const int MaxAttempts = 3;

    public string ProviderName => Source;

    public async Task<NutritionDataResult?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(barcode))
            return null;

        var normalizedBarcode = barcode.Trim();

        using var response = await SendWithRetryAsync(
            $"api/v3/product/{Uri.EscapeDataString(normalizedBarcode)}",
            cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        await using var stream =
            await response.Content.ReadAsStreamAsync(cancellationToken);

        using var document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);

        var root = document.RootElement;

        if (!root.TryGetProperty("product", out var product))
            return null;

        var productName = GetString(product, "product_name");

        if (string.IsNullOrWhiteSpace(productName))
            return null;

        var nutriments = product.TryGetProperty("nutriments", out var values)
            ? values
            : default;

        return new NutritionDataResult
        {
            ProductName = productName,
            Brand = GetString(product, "brands"),
            Barcode = normalizedBarcode,

            MeasurementBasis = NutritionMeasurementBasis.Per100Grams,
            CategoriesTags = GetStringArray(product, "categories_tags"),
            EnergyKcal = GetDecimal(nutriments, "energy-kcal_100g"),
            Protein = GetDecimal(nutriments, "proteins_100g"),
            Carbohydrates = GetDecimal(nutriments, "carbohydrates_100g"),
            Sugars = GetDecimal(nutriments, "sugars_100g"),
            Fat = GetDecimal(nutriments, "fat_100g"),
            SaturatedFat = GetDecimal(nutriments, "saturated-fat_100g"),
            Fiber = GetDecimal(nutriments, "fiber_100g"),
            Salt = GetDecimal(nutriments, "salt_100g"),
            SodiumMg = GetDecimal(nutriments, "sodium_100g") * 1000m,

            Ingredients = GetString(product, "ingredients_text"),
            IngredientAnalysisTags = GetStringArray(
    product,
    "ingredients_analysis_tags"),
            LabelsTags = GetStringArray(
    product,
    "labels_tags"),
            AllergenTags = GetStringArray(
    product,
    "allergens_tags"),
            TracesTags = GetStringArray(
    product,
    "traces_tags"),
            SourceName = Source,
            SourceUrl = $"https://world.openfoodfacts.org/product/{normalizedBarcode}",
            RetrievedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        string relativeUri,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var response = await httpClient.GetAsync(
                    relativeUri,
                    cancellationToken);

                if (!IsTransient(response.StatusCode) || attempt >= MaxAttempts)
                {
                    if (!response.IsSuccessStatusCode &&
                        response.StatusCode != System.Net.HttpStatusCode.NotFound)
                    {
                        logger.LogError(
                            "Open Food Facts returned HTTP {StatusCode} after {Attempt} attempt(s).",
                            (int)response.StatusCode,
                            attempt);
                    }

                    return response;
                }

                var delay = response.Headers.RetryAfter?.Delta ??
                    TimeSpan.FromMilliseconds(250 * attempt);
                logger.LogWarning(
                    "Open Food Facts returned transient HTTP {StatusCode}; retrying attempt {NextAttempt} of {MaxAttempts}.",
                    (int)response.StatusCode,
                    attempt + 1,
                    MaxAttempts);
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
            catch (HttpRequestException exception) when (attempt < MaxAttempts)
            {
                logger.LogWarning(
                    exception,
                    "Open Food Facts request failed; retrying attempt {NextAttempt} of {MaxAttempts}.",
                    attempt + 1,
                    MaxAttempts);
                await Task.Delay(
                    TimeSpan.FromMilliseconds(250 * attempt),
                    cancellationToken);
            }
            catch (TaskCanceledException exception)
                when (!cancellationToken.IsCancellationRequested &&
                      attempt < MaxAttempts)
            {
                logger.LogWarning(
                    exception,
                    "Open Food Facts request timed out; retrying attempt {NextAttempt} of {MaxAttempts}.",
                    attempt + 1,
                    MaxAttempts);
                await Task.Delay(
                    TimeSpan.FromMilliseconds(250 * attempt),
                    cancellationToken);
            }
        }
    }

    private static bool IsTransient(System.Net.HttpStatusCode statusCode)
        => statusCode == System.Net.HttpStatusCode.RequestTimeout ||
           (int)statusCode == 429 ||
           (int)statusCode >= 500;

    private static string? GetString(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String)
            return null;

        return value.GetString();
    }

    private static decimal? GetDecimal(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value))
            return null;

        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetDecimal(out var number))
            return number;

        if (value.ValueKind == JsonValueKind.String &&
            decimal.TryParse(
                value.GetString(),
                NumberStyles.Any,
                CultureInfo.InvariantCulture,
                out number))
            return number;

        return null;
    }
    private static IReadOnlyCollection<string> GetStringArray(
    JsonElement element,
    string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

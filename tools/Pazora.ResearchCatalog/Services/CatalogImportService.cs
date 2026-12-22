using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

public sealed class CatalogImportService(TimeProvider? timeProvider = null)
{
    private const int MaximumProductsPerImport = 50_000;
    private const int MaximumVariantsPerProduct = 1_000;
    private static readonly JsonSerializerOptions HashJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public PublicCatalogSnapshot Import(ExternalCatalogImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(import.Source);
        ArgumentNullException.ThrowIfNull(import.Products);

        ValidateSource(import.Source);

        if (import.Products.Count == 0)
            throw new InvalidDataException("The import must contain at least one product.");

        if (import.Products.Count > MaximumProductsPerImport)
            throw new InvalidDataException($"An import cannot exceed {MaximumProductsPerImport} products.");

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var products = new List<PublicCatalogProductSnapshot>(import.Products.Count);

        foreach (var item in import.Products)
        {
            ValidateProduct(item);

            if (!seenIds.Add(item.ExternalId.Trim()))
                throw new InvalidDataException($"Duplicate external product ID: {item.ExternalId}");

            var variants = new List<PublicCatalogVariantSnapshot>(item.Variants.Count);
            var seenVariantIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var variant in item.Variants)
            {
                ValidateVariant(variant, item.ExternalId);

                if (!seenVariantIds.Add(variant.ExternalId.Trim()))
                    throw new InvalidDataException($"Duplicate variant ID {variant.ExternalId} for product {item.ExternalId}.");

                variants.Add(new PublicCatalogVariantSnapshot
                {
                    ExternalId = variant.ExternalId.Trim(),
                    Name = variant.Name.Trim(),
                    Barcode = NormalizeOptional(variant.Barcode),
                    UnitLabel = NormalizeOptional(variant.UnitLabel),
                    Price = variant.Price,
                    CurrencyCode = variant.CurrencyCode.Trim().ToUpperInvariant(),
                    Availability = variant.Availability,
                    ProductUrl = NormalizeOptional(variant.ProductUrl)
                });
            }

            products.Add(new PublicCatalogProductSnapshot
            {
                ExternalId = item.ExternalId.Trim(),
                Name = item.Name.Trim(),
                CategoryPath = item.CategoryPath.Trim(),
                Brand = NormalizeOptional(item.Brand),
                Barcode = NormalizeOptional(item.Barcode),
                UnitLabel = NormalizeOptional(item.UnitLabel),
                Price = item.Price,
                CurrencyCode = item.CurrencyCode.Trim().ToUpperInvariant(),
                Availability = item.Availability,
                ProductUrl = NormalizeOptional(item.ProductUrl),
                ImageUrl = NormalizeOptional(item.ImageUrl),
                Variants = variants
            });
        }

        var canonicalContent = JsonSerializer.SerializeToUtf8Bytes(products, HashJsonOptions);
        var hash = Convert.ToHexString(SHA256.HashData(canonicalContent)).ToLowerInvariant();
        var capturedAt = import.Source.CapturedAtUtc.ToUniversalTime();
        var sourceKey = MakeSafeKey(import.Source.Name);
        var snapshotId = $"{sourceKey}-{capturedAt:yyyyMMddHHmmss}-{hash[..12]}";

        return new PublicCatalogSnapshot
        {
            SnapshotId = snapshotId,
            ContentSha256 = hash,
            SourceName = import.Source.Name.Trim(),
            SourceUrl = import.Source.SourceUrl.Trim(),
            TermsUrl = NormalizeOptional(import.Source.TermsUrl),
            CaptureMethod = import.Source.CaptureMethod.Trim(),
            CapturedAtUtc = capturedAt,
            ImportedAtUtc = _timeProvider.GetUtcNow(),
            ProductCount = products.Count,
            Products = products
        };
    }

    private static void ValidateSource(CatalogSourceMetadata source)
    {
        if (string.IsNullOrWhiteSpace(source.Name))
            throw new InvalidDataException("Source name is required.");

        ValidateHttpUrl(source.SourceUrl, "Source URL");

        if (!string.IsNullOrWhiteSpace(source.TermsUrl))
            ValidateHttpUrl(source.TermsUrl, "Terms URL");

        if (string.IsNullOrWhiteSpace(source.CaptureMethod))
            throw new InvalidDataException("Capture method is required.");

        if (source.CapturedAtUtc == default)
            throw new InvalidDataException("Capture timestamp is required.");
    }

    private static void ValidateProduct(ExternalCatalogProduct item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrWhiteSpace(item.ExternalId))
            throw new InvalidDataException("Every product must have a source-specific external ID.");

        if (string.IsNullOrWhiteSpace(item.Name))
            throw new InvalidDataException($"Product {item.ExternalId} has no name.");

        if (string.IsNullOrWhiteSpace(item.CategoryPath))
            throw new InvalidDataException($"Product {item.ExternalId} has no category path.");

        ValidatePriceAndCurrency(item.Price, item.CurrencyCode, $"Product {item.ExternalId}");

        if (!Enum.IsDefined(item.Availability))
            throw new InvalidDataException($"Product {item.ExternalId} has an unknown availability value.");

        if (!string.IsNullOrWhiteSpace(item.ProductUrl))
            ValidateHttpUrl(item.ProductUrl, $"Product URL for {item.ExternalId}");

        if (!string.IsNullOrWhiteSpace(item.ImageUrl))
            ValidateHttpUrl(item.ImageUrl, $"Image URL for {item.ExternalId}");

        if (item.Variants is null)
            throw new InvalidDataException($"Variants collection for product {item.ExternalId} cannot be null.");

        if (item.Variants.Count > MaximumVariantsPerProduct)
            throw new InvalidDataException($"Product {item.ExternalId} exceeds {MaximumVariantsPerProduct} variants.");
    }

    private static void ValidateVariant(ExternalCatalogVariant variant, string productId)
    {
        ArgumentNullException.ThrowIfNull(variant);

        if (string.IsNullOrWhiteSpace(variant.ExternalId))
            throw new InvalidDataException($"A variant of product {productId} has no source-specific external ID.");

        if (string.IsNullOrWhiteSpace(variant.Name))
            throw new InvalidDataException($"Variant {variant.ExternalId} of product {productId} has no name.");

        ValidatePriceAndCurrency(variant.Price, variant.CurrencyCode, $"Variant {variant.ExternalId}");

        if (!Enum.IsDefined(variant.Availability))
            throw new InvalidDataException($"Variant {variant.ExternalId} has an unknown availability value.");

        if (!string.IsNullOrWhiteSpace(variant.ProductUrl))
            ValidateHttpUrl(variant.ProductUrl, $"Product URL for variant {variant.ExternalId}");
    }

    private static void ValidatePriceAndCurrency(decimal price, string currencyCode, string itemLabel)
    {
        if (price < 0)
            throw new InvalidDataException($"{itemLabel} has a negative price.");

        if (string.IsNullOrWhiteSpace(currencyCode) ||
            currencyCode.Trim().Length != 3 ||
            currencyCode.Trim().Any(character => !char.IsAsciiLetter(character)))
            throw new InvalidDataException($"{itemLabel} has an invalid ISO-style currency code.");
    }

    private static void ValidateHttpUrl(string value, string fieldName)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidDataException($"{fieldName} must be an absolute HTTP or HTTPS URL.");
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string MakeSafeKey(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character))
                builder.Append(character);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        var result = builder.ToString().Trim('-');
        return string.IsNullOrWhiteSpace(result) ? "catalog-source" : result;
    }
}

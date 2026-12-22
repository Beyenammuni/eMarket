using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

public sealed class CatalogImportService(TimeProvider? timeProvider = null)
{
    private const int MaximumProductsPerImport = 50_000;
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
                ImageUrl = NormalizeOptional(item.ImageUrl)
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

        if (item.Price < 0)
            throw new InvalidDataException($"Product {item.ExternalId} has a negative price.");

        if (string.IsNullOrWhiteSpace(item.CurrencyCode) ||
            item.CurrencyCode.Trim().Length != 3 ||
            item.CurrencyCode.Any(character => !char.IsAsciiLetter(character)))
            throw new InvalidDataException($"Product {item.ExternalId} has an invalid ISO-style currency code.");

        if (!Enum.IsDefined(item.Availability))
            throw new InvalidDataException($"Product {item.ExternalId} has an unknown availability value.");

        if (!string.IsNullOrWhiteSpace(item.ProductUrl))
            ValidateHttpUrl(item.ProductUrl, $"Product URL for {item.ExternalId}");

        if (!string.IsNullOrWhiteSpace(item.ImageUrl))
            ValidateHttpUrl(item.ImageUrl, $"Image URL for {item.ExternalId}");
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

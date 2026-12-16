
namespace eMarket.Domain.Catalog.Products.Nutrition;

public sealed class ProductAllergen
{
    private ProductAllergen()
    {
    }

    private ProductAllergen(
        Guid id,
        ProductId productId,
        AllergenType allergen,
        AllergenPresence presence,
        string source,
        string? sourceTag)
    {
        Id = id;
        ProductId = productId;
        Allergen = allergen;
        Presence = presence;
        Source = source;
        SourceTag = sourceTag;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }

    public ProductId ProductId { get; private set; } = default!;

    public AllergenType Allergen { get; private set; }

    public AllergenPresence Presence { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string? SourceTag { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public static ProductAllergen Create(
        ProductId productId,
        AllergenType allergen,
        AllergenPresence presence,
        string source = "Merchant",
        string? sourceTag = null)
    {
        ArgumentNullException.ThrowIfNull(productId);

        if (!Enum.IsDefined(allergen))
            throw new ArgumentOutOfRangeException(nameof(allergen));

        if (!Enum.IsDefined(presence))
            throw new ArgumentOutOfRangeException(nameof(presence));

        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (source.Trim().Length > 100)
            throw new ArgumentException(
                "Allergen source cannot exceed 100 characters.",
                nameof(source));

        if (sourceTag?.Length > 200)
            throw new ArgumentException(
                "Allergen source tag cannot exceed 200 characters.",
                nameof(sourceTag));

        return new ProductAllergen(
            Guid.NewGuid(),
            productId,
            allergen,
            presence,
            source.Trim(),
            sourceTag?.Trim());
    }
}

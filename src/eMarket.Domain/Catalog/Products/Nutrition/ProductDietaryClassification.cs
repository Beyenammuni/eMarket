namespace eMarket.Domain.Catalog.Products.Nutrition;

public enum DietaryClassificationType
{
    Vegetarian = 1,
    Vegan = 2,
    GlutenFree = 3,
    LactoseFree = 4
}

public enum DietaryCompatibilityStatus
{
    Compatible = 1,
    NotCompatible = 2,
    Unknown = 3
}

public sealed class ProductDietaryClassification
{
    private ProductDietaryClassification() { }

    private ProductDietaryClassification(
        Guid id,
        ProductId productId,
        DietaryClassificationType type,
        DietaryCompatibilityStatus status,
        string source,
        string? sourceTag)
    {
        Id = id;
        ProductId = productId;
        Type = type;
        Status = status;
        Source = source;
        SourceTag = sourceTag;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }

    public ProductId ProductId { get; private set; } = default!;

    public DietaryClassificationType Type { get; private set; }

    public DietaryCompatibilityStatus Status { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string? SourceTag { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public static ProductDietaryClassification Create(
        ProductId productId,
        DietaryClassificationType type,
        DietaryCompatibilityStatus status,
        string source,
        string? sourceTag)
    {
        ArgumentNullException.ThrowIfNull(productId);

        if (!Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type));

        if (!Enum.IsDefined(status))
            throw new ArgumentOutOfRangeException(nameof(status));

        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        return new ProductDietaryClassification(
            Guid.NewGuid(),
            productId,
            type,
            status,
            source.Trim(),
            sourceTag?.Trim());
    }
}

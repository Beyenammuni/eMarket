namespace eMarket.Domain.Catalog.Products;

public sealed class ProductImage
{
    private ProductImage() { }

    private ProductImage(
        ProductId productId,
        string imageUrl,
        string altText,
        int displayOrder,
        bool isPrimary)
    {
        Id = Guid.NewGuid();
        ProductId = productId;
        ImageUrl = imageUrl;
        AltText = altText;
        DisplayOrder = displayOrder;
        IsPrimary = isPrimary;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public ProductId ProductId { get; private set; } = default!;
    public string ImageUrl { get; private set; } = string.Empty;
    public string AltText { get; private set; } = string.Empty;
    public int DisplayOrder { get; private set; }
    public bool IsPrimary { get; private set; }
    public DateTime CreatedAt { get; private set; }

    internal static ProductImage Create(
        ProductId productId,
        string imageUrl,
        string altText,
        int displayOrder,
        bool isPrimary)
        => new(productId, imageUrl, altText, displayOrder, isPrimary);
}
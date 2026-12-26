using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity;

namespace eMarket.Domain.Identity.Wishlist;

public sealed class CustomerWishlistItem
{
    private CustomerWishlistItem()
    {
    }

    public Guid Id { get; private set; }
    public UserId CustomerId { get; private set; } = default!;
    public ProductId ProductId { get; private set; } = default!;
    public DateTime CreatedAtUtc { get; private set; }

    public static CustomerWishlistItem Create(
        UserId customerId,
        ProductId productId)
    {
        ArgumentNullException.ThrowIfNull(customerId);
        ArgumentNullException.ThrowIfNull(productId);

        return new CustomerWishlistItem
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            ProductId = productId,
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}

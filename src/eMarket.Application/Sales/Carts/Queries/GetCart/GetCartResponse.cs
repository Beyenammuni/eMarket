using eMarket.Domain.Common;
using eMarket.Application.Sales.Carts;

namespace eMarket.Application.Sales.Carts.Queries.GetCart;

public sealed record GetCartResponse(
    Guid Id,
    int TotalItems,
    decimal TotalAmount,
    decimal ShippingFee,
    List<CartItemResponse> Items);

public sealed record CartItemResponse(
    Guid CartItemId,
    Guid ProductId,
    Guid? VariantId,
    decimal UnitPrice,
    Currency Currency,
    int Quantity,
    decimal TotalPrice,
    int StockQuantity,
    string ProductStatus,
    Guid BusinessId,
    string Name,
    string? ImageUrl,
    IReadOnlyList<SelectedProductOptionSnapshot> SelectedOptions);
    IReadOnlyList<SelectedProductOptionSnapshot> SelectedOptions);

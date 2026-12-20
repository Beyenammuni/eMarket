namespace eMarket.Application.Sales.Orders.Commands.CreateOrder;

public sealed record CreateOrderResponse(
    Guid Id,
    decimal TotalAmount,
    decimal ShippingFee,
    string Status,
    int TotalItems,
    Guid CheckoutId,
    IReadOnlyList<CreateOrderSubOrderResponse> Orders);

public sealed record CreateOrderSubOrderResponse(
    Guid Id,
    Guid BusinessId,
    decimal TotalAmount,
    decimal ShippingFee,
    int TotalItems,
    string Status);

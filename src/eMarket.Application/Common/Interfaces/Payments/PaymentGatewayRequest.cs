namespace eMarket.Application.Common.Interfaces.Payments;

public sealed record PaymentGatewayRequest(
    Guid PaymentId,
    Guid? OrderId,
    Guid? SubscriptionId,
    PaymentGatewayPaymentType PaymentType,
    decimal Amount,
    string Currency,
    string ReturnUrl,
    PaymentBuyer Buyer,
    PaymentGatewayMerchant Merchant,
    PaymentGatewayAddress DeliveryAddress,
    IReadOnlyCollection<PaymentGatewayItem> Items,
    Guid? PurchaseOrderId = null,
    Guid? CheckoutId = null)
{
    public PurchaseOrderCheckout? PurchaseOrderCheckout { get; init; }
}

public enum PaymentGatewayPaymentType
{
    Order = 1,
    Subscription = 2,
    B2BPurchaseOrder = 3
}

public sealed record PaymentBuyer(
    Guid Id,
    string Name,
    string Surname,
    string Email,
    string Phone,
    string IdentityNumber);

public sealed record PaymentGatewayMerchant(
    string SubMerchantKey,
    decimal PlatformCommissionRate);

public sealed record PaymentGatewayAddress(
    string FullName,
    string PhoneNumber,
    string AddressLine,
    string City,
    string District,
    string PostalCode,
    string Neighborhood,
    string Street,
    string BuildingNumber,
    string ApartmentNumber,
    decimal? Latitude,
    decimal? Longitude);

public sealed record PaymentGatewayItem(
    Guid ProductId,
    string Name,
    decimal Price,
    int Quantity,
    PaymentGatewayMerchant? Merchant = null,
    decimal? OriginalSellerAmount = null);

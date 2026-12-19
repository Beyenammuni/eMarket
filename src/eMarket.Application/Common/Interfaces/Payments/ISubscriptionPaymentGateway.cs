namespace eMarket.Application.Common.Interfaces.Payments;

public interface ISubscriptionPaymentGateway
{
    Task<SubscriptionPaymentGatewayResult> CreateCheckoutFormAsync(
        SubscriptionPaymentGatewayRequest request,
        CancellationToken cancellationToken = default);



    Task<SubscriptionCheckoutResult> GetCheckoutResultAsync(
        string token,
        CancellationToken cancellationToken = default);

    Task<SubscriptionGatewayOperationResult> CancelAsync(
        string subscriptionReferenceCode,
        CancellationToken cancellationToken = default);
}

public sealed record SubscriptionPaymentGatewayRequest(
    Guid PaymentId,
    decimal MonthlyAmount,
    string Currency,
    string ReturnUrl,
    SubscriptionPaymentBuyer Buyer,
    SubscriptionPaymentAddress Address);

public sealed record SubscriptionPaymentBuyer(
    string Name,
    string Surname,
    string Email,
    string Phone,
    string IdentityNumber);

public sealed record SubscriptionPaymentAddress(
    string FullName,
    string PhoneNumber,
    string AddressLine,
    string City,
    string District,
    string PostalCode,
    string Neighborhood,
    string Street,
    string BuildingNumber,
    string ApartmentNumber);
public sealed record SubscriptionPaymentGatewayResult(
    bool IsSuccess,
    string? CheckoutFormContent,
    string? Token,
    string? Error)
{
    public string? PricingPlanReferenceCode { get; init; }
}

public sealed record SubscriptionCheckoutResult(
    bool IsSuccess,
    Guid? PaymentId,
    string? SubscriptionReferenceCode,
    string? PricingPlanReferenceCode,
    string? CustomerReferenceCode,
    string? SubscriptionStatus,
    string? Error);

public sealed record SubscriptionGatewayOperationResult(bool IsSuccess, string? Error);

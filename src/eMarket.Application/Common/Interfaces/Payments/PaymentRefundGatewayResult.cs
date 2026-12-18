namespace eMarket.Application.Common.Interfaces.Payments;

public sealed record PaymentRefundGatewayResult(
    bool IsSuccess,
    bool IsUnknown,
    string? ProviderReference,
    string? Error);

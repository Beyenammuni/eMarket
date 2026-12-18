namespace eMarket.Domain.Payments;

/// <summary>
/// iyzico's immutable basket-item payment breakdown required for safe item-level refunds.
/// </summary>
public sealed record PaymentTransactionReference(
    string ItemId,
    string PaymentTransactionId,
    decimal Price,
    decimal PaidPrice);

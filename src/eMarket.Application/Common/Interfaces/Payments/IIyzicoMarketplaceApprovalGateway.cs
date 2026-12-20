namespace eMarket.Application.Common.Interfaces.Payments;

/// <summary>
/// Performs iyzico Marketplace item-level approval operations.
/// Call approval only after the corresponding order item is confirmed delivered.
/// </summary>
public interface IIyzicoMarketplaceApprovalGateway
{
    Task<MarketplaceApprovalResult> ApproveItemAsync(
        string paymentTransactionId,
        string conversationId,
        CancellationToken cancellationToken = default);

    Task<MarketplaceApprovalResult> DisapproveItemAsync(
        string paymentTransactionId,
        string conversationId,
        CancellationToken cancellationToken = default);
}

public sealed record MarketplaceApprovalResult(
    bool IsSuccess,
    bool IsUnknown,
    string? PaymentTransactionId,
    string? Error);

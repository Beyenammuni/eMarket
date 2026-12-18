using eMarket.Application.Common.Interfaces.Payments;

namespace eMarket.Infrastructure.Payments;

public sealed class MockPaymentGateway : IPaymentGateway
{
    public Task<PaymentGatewayResult> CreatePaymentAsync(
        PaymentGatewayRequest request,
        CancellationToken cancellationToken = default)
    {
        var providerPaymentId = $"MOCK-{Guid.NewGuid():N}";
        var paymentUrl = $"http://localhost:7172/checkout/{providerPaymentId}";
        return Task.FromResult(new PaymentGatewayResult(true, paymentUrl, providerPaymentId, null));
    }

    public Task<PaymentCheckoutResult> GetCheckoutResultAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentCheckoutResult(
            true, token, null, null, null, null, null, null));
    }

    public Task<PaymentCheckoutResult> GetPaymentResultAsync(
        string providerPaymentId,
        string paymentConversationId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentCheckoutResult(
            false, providerPaymentId, "Mock payment verification is not implemented.",
            paymentConversationId, null, null, null, null)
        {
            VerificationStatus = PaymentVerificationStatus.Unknown
        });
    }

    public Task<PaymentRefundGatewayResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal amount,
        string conversationId,
        string ipAddress,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentRefundGatewayResult(
            true, false, $"MOCK-REFUND-{Guid.NewGuid():N}", null));
    }

    public Task<PaymentRefundGatewayResult> RefundPaymentTransactionAsync(
        string paymentTransactionId,
        decimal amount,
        string currency,
        string conversationId,
        string ipAddress,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentRefundGatewayResult(
            true, false, $"MOCK-ITEM-REFUND-{Guid.NewGuid():N}", null));
    }
}

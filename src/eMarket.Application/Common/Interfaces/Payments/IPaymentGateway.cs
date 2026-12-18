using eMarket.Application.Common.Interfaces.Payments;

public interface IPaymentGateway
{
    Task<PaymentGatewayResult> CreatePaymentAsync(
        PaymentGatewayRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentCheckoutResult> GetCheckoutResultAsync(
        string token,
        CancellationToken cancellationToken = default);
    Task<PaymentCheckoutResult> GetPaymentResultAsync(
    string providerPaymentId,
    string paymentConversationId,
    CancellationToken cancellationToken = default);

    Task<PaymentRefundGatewayResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal amount,
        string conversationId,
        string ipAddress,
        CancellationToken cancellationToken = default);
}

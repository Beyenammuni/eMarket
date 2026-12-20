using eMarket.Application.Common.Interfaces.Payments;
using Iyzipay;
using Iyzipay.Model;
using Iyzipay.Request;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eMarket.Infrastructure.Payments.Iyzico;

/// <summary>
/// Thin adapter for iyzico Marketplace item approval.
/// This adapter deliberately does not decide when an order is deliverable.
/// </summary>
internal sealed class IyzicoMarketplaceApprovalGateway
    : IIyzicoMarketplaceApprovalGateway
{
    private readonly IyzicoOptions _options;
    private readonly ILogger<IyzicoMarketplaceApprovalGateway> _logger;

    public IyzicoMarketplaceApprovalGateway(
        IOptions<IyzicoOptions> options,
        ILogger<IyzicoMarketplaceApprovalGateway> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<MarketplaceApprovalResult> ApproveItemAsync(
        string paymentTransactionId,
        string conversationId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            paymentTransactionId,
            conversationId,
            approve: true,
            cancellationToken);

    public Task<MarketplaceApprovalResult> DisapproveItemAsync(
        string paymentTransactionId,
        string conversationId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            paymentTransactionId,
            conversationId,
            approve: false,
            cancellationToken);

    private async Task<MarketplaceApprovalResult> SendAsync(
        string paymentTransactionId,
        string conversationId,
        bool approve,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(paymentTransactionId) ||
            string.IsNullOrWhiteSpace(conversationId))
        {
            return new MarketplaceApprovalResult(
                false,
                false,
                null,
                "Payment transaction ID and conversation ID are required.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var options = new Iyzipay.Options
        {
            ApiKey = _options.ApiKey,
            SecretKey = _options.SecretKey,
            BaseUrl = _options.BaseUrl
        };

        var request = new CreateApprovalRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = conversationId,
            PaymentTransactionId = paymentTransactionId
        };

        try
        {
            string? responseStatus;
            string? responseTransactionId;
            string? responseError;

            if (approve)
            {
                var response = await Approval.Create(request, options);
                responseStatus = response?.Status;
                responseTransactionId = response?.PaymentTransactionId;
                responseError = response?.ErrorMessage;
            }
            else
            {
                var response = await Disapproval.Create(request, options);
                responseStatus = response?.Status;
                responseTransactionId = response?.PaymentTransactionId;
                responseError = response?.ErrorMessage;
            }

            if (string.IsNullOrWhiteSpace(responseStatus))
            {
                return new MarketplaceApprovalResult(
                    false,
                    true,
                    responseTransactionId,
                    "iyzico returned an empty item approval response. Reconcile before retrying.");
            }

            if (!string.Equals(
                    responseStatus,
                    Status.SUCCESS.ToString(),
                    StringComparison.OrdinalIgnoreCase))
            {
                return new MarketplaceApprovalResult(
                    false,
                    false,
                    responseTransactionId,
                    responseError ??
                        (approve
                            ? "iyzico did not confirm item approval."
                            : "iyzico did not confirm item disapproval."));
            }

            if (!string.Equals(
                    responseTransactionId,
                    paymentTransactionId,
                    StringComparison.Ordinal))
            {
                return new MarketplaceApprovalResult(
                    false,
                    true,
                    responseTransactionId,
                    "iyzico returned a different payment transaction ID. Reconcile before retrying.");
            }

            return new MarketplaceApprovalResult(
                true,
                false,
                responseTransactionId,
                null);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "iyzico Marketplace {Operation} result is unknown. PaymentTransactionId: {PaymentTransactionId}, ConversationId: {ConversationId}",
                approve ? "approval" : "disapproval",
                paymentTransactionId,
                conversationId);

            return new MarketplaceApprovalResult(
                false,
                true,
                null,
                "The iyzico item approval result is unknown. Reconcile before retrying.");
        }
    }
}

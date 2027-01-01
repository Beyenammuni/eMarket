using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace eMarket.Application.Sales.Payments.Services;

public sealed class OrderPaymentConfirmationService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IPaymentGateway _paymentGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly OrderStockReleaseService _stockReleaseService;
    private readonly ILogger<OrderPaymentConfirmationService> _logger;
    private readonly IBusinessDbContext _businessDb;

    public OrderPaymentConfirmationService(
        IOrderRepository orderRepository,
        IPaymentGateway paymentGateway,
        IUnitOfWork unitOfWork,
        OrderStockReleaseService stockReleaseService,
        ILogger<OrderPaymentConfirmationService> logger,
        IBusinessDbContext businessDb)
    {
        _orderRepository = orderRepository;
        _paymentGateway = paymentGateway;
        _unitOfWork = unitOfWork;
        _stockReleaseService = stockReleaseService;
        _logger = logger;
        _businessDb = businessDb;
    }

    public async Task<Result> ConfirmAsync(
        Payment payment,
        string token,
        CancellationToken cancellationToken = default,
        PaymentCheckoutResult? verifiedResult = null)
    {
        if (payment.OrderId is null ||
            string.IsNullOrWhiteSpace(payment.CheckoutToken) ||
            !string.Equals(payment.CheckoutToken, token, StringComparison.Ordinal))
        {
            return Result.Failure(PaymentErrors.InvalidStatus);
        }

        var paymentAlreadySucceeded = payment.Status == PaymentStatus.Succeeded;

        if (!paymentAlreadySucceeded && payment.Status != PaymentStatus.Pending)
            return Result.Failure(PaymentErrors.InvalidStatus);

        var primaryOrder = await _orderRepository.GetByIdWithItemsAsync(
            OrderId.Create(payment.OrderId.Value),
            cancellationToken);

        if (primaryOrder is null)
            return Result.Failure(OrderErrors.NotFound);

        var orders = primaryOrder.CheckoutId.HasValue
            ? await _orderRepository.GetByCheckoutIdWithItemsAsync(
                primaryOrder.CheckoutId.Value,
                cancellationToken)
            : new List<Order> { primaryOrder };

        if (orders.Count == 0 ||
            orders.Any(x => x.UserId != primaryOrder.UserId || !x.Items.Any()))
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        var expectedBasketId = (primaryOrder.CheckoutId ?? primaryOrder.Id.Value).ToString();
        var checkout = verifiedResult ??
            await _paymentGateway.GetCheckoutResultAsync(
                payment.CheckoutToken,
                cancellationToken);

        _logger.LogInformation(
            """
            iyzico Checkout Verification:
            Expected ConversationId: {ExpectedConversationId}
            Actual ConversationId: {ActualConversationId}
            Expected BasketId: {ExpectedBasketId}
            Actual BasketId: {ActualBasketId}
            VerificationStatus: {VerificationStatus}
            """,
            payment.Id.Value,
            checkout.ConversationId,
            expectedBasketId,
            checkout.BasketId,
            checkout.VerificationStatus);

        if ((!string.IsNullOrWhiteSpace(checkout.ConversationId) &&
             !string.Equals(
                 checkout.ConversationId,
                 payment.Id.Value.ToString(),
                 StringComparison.OrdinalIgnoreCase)) ||
            !string.Equals(
                checkout.BasketId,
                expectedBasketId,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                new Error("Payment.ReferenceMismatch", "The payment references do not match."));
        }

        if (checkout.VerificationStatus == PaymentVerificationStatus.Failed)
        {
            var failedResult = payment.MarkAsFailed();
            if (failedResult.IsFailure)
                return failedResult;

            return await _stockReleaseService.ReleaseManyAsync(
                orders,
                cancellationToken);
        }

        if (checkout.PaymentId is null)
            return Result.Failure(new Error("Payment.NotVerified", "Provider payment ID is required."));
        if (orders.Sum(order => order.TotalAmount) != payment.Amount.Amount)
            return Result.Failure(new Error("Payment.AmountMismatch", "Order total differs from payment."));
        var validation = ValidateSettlement(checkout, payment.Amount.Amount, payment.Amount.Currency.ToString());
        if (validation.IsFailure)
            return validation;

        if (!string.IsNullOrWhiteSpace(payment.ProviderPaymentId) &&
            !string.Equals(payment.ProviderPaymentId, checkout.PaymentId, StringComparison.Ordinal))
        {
            return Result.Failure(
                new Error(
                    "Payment.ProviderPaymentIdMismatch",
                    "The provider payment ID does not match."));
        }

        // Use the immutable checkout-time commission snapshot.
        // Validate it before changing payment or order state.
        var allocationResult = CommissionSnapshotOrderAllocation.Create(payment, orders);
        if (allocationResult.IsFailure)
            return Result.Failure(allocationResult.Error);

        var commissionAllocations = allocationResult.Value!;

        // A retry for an already-succeeded payment repairs missing ledger entries
        // without repeating payment/order state transitions or domain events.
        if (!paymentAlreadySucceeded)
        {
            if (checkout.PaymentTransactions.Count > 0)
            {
                var transactionResult = payment.SetProviderTransactions(checkout.PaymentTransactions);
                if (transactionResult.IsFailure)
                    return transactionResult;
            }

            var paymentResult = payment.MarkAsSucceeded("iyzico", checkout.PaymentId);
            if (paymentResult.IsFailure)
                return paymentResult;

            foreach (var order in orders)
            {
                var orderResult = order.MarkAsPaid();
                if (orderResult.IsFailure)
                    return orderResult;
            }
        }

        // Recognize each seller's original checkout-time commission.
        foreach (var allocation in commissionAllocations)
        {
            if (allocation.Commission <= 0m)
                continue;

            var idempotencyKey =
                $"B2C:PAYMENT:{payment.Id.Value:N}:ORDER:{allocation.Order.Id.Value:N}";

            var alreadyRecorded = await _businessDb.PlatformRevenueLedgerEntries
                .AnyAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

            if (alreadyRecorded)
                continue;

            _businessDb.PlatformRevenueLedgerEntries.Add(
                PlatformRevenueLedgerEntry.Recognize(
                    PlatformRevenueCategory.B2CMarketplaceCommission,
                    "Payment",
                    payment.Id.Value,
                    allocation.Order.BusinessId.Value,
                    allocation.Order.TotalAmount,
                    allocation.Commission,
                    payment.Amount.Currency.ToString(),
                    idempotencyKey,
                    payment.Provider,
                    payment.ProviderPaymentId,
                    DateTime.UtcNow));
        }

        try
        {
            // Payment state, paid orders, and revenue ledger rows are committed
            // together. UpdatedAt concurrency prevents a duplicate callback
            // from committing a second transition or ledger recognition.
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another callback won the payment state transition. The unit of
            // work rolls back this attempt; the provider can retry/status-check.
            return Result.Failure(new Error(
                "Payment.ConfirmationInProgress",
                "Another payment confirmation was committed concurrently. Retry the payment status check."));
        }
    }

    internal static Result ValidateSettlement(PaymentCheckoutResult checkout, decimal expectedAmount, string currency)
    {
        if (!checkout.IsSuccess || checkout.VerificationStatus != PaymentVerificationStatus.Succeeded ||
            checkout.FraudStatus != 1 || string.IsNullOrWhiteSpace(checkout.PaymentId))
            return Result.Failure(new Error("Payment.NotVerified", "The payment has not been verified as successful."));

        const NumberStyles format = NumberStyles.AllowDecimalPoint;
        if (!decimal.TryParse(checkout.Price, format, CultureInfo.InvariantCulture, out var price) ||
            !decimal.TryParse(checkout.PaidPrice, format, CultureInfo.InvariantCulture, out var paid))
            return Result.Failure(new Error("Payment.InvalidAmount", "The payment amount returned by iyzico is invalid."));

        if (expectedAmount <= 0 || price != expectedAmount || paid != expectedAmount)
            return Result.Failure(new Error("Payment.AmountMismatch", "The payment amount does not match."));
        if (!string.Equals(checkout.Currency, currency, StringComparison.OrdinalIgnoreCase))
            return Result.Failure(new Error("Payment.CurrencyMismatch", "The payment currency does not match."));
        return Result.Success();
    }
}

using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eMarket.Infrastructure.BackgroundJobs;

public sealed class ExpiredOrderPaymentWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan UnpaidOrderLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProviderRetryDelay = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredOrderPaymentWorker> _logger;

    public ExpiredOrderPaymentWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredOrderPaymentWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessExpiredOrdersAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Error while processing expired unpaid orders.");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ProcessExpiredOrdersAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var orderRepository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var paymentRepository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var confirmationService = scope.ServiceProvider.GetRequiredService<OrderPaymentConfirmationService>();
        var paymentGateway = scope.ServiceProvider.GetRequiredService<IPaymentGateway>();
        var stockReleaseService = scope.ServiceProvider.GetRequiredService<OrderStockReleaseService>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var now = DateTime.UtcNow;
        var expiredOrderIds = await orderRepository.GetExpiredPendingOrderIdsAsync(
            now.Subtract(UnpaidOrderLifetime),
            cancellationToken);

        var processedCheckouts = new HashSet<Guid>();

        foreach (var orderId in expiredOrderIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var order = await orderRepository.GetByIdWithItemsAsync(
                    OrderId.Create(orderId),
                    cancellationToken);

                if (order is null ||
                    order.Status != OrderStatus.PendingPayment ||
                    order.StockReleased)
                {
                    continue;
                }

                if (order.CheckoutId.HasValue &&
                    !processedCheckouts.Add(order.CheckoutId.Value))
                {
                    continue;
                }

                var checkoutOrders = order.CheckoutId.HasValue
                    ? await orderRepository.GetByCheckoutIdWithItemsAsync(
                        order.CheckoutId.Value,
                        cancellationToken)
                    : new List<Order> { order };

                if (checkoutOrders.Count == 0 ||
                    checkoutOrders.Any(x =>
                        x.Status != OrderStatus.PendingPayment ||
                        x.StockReleased ||
                        x.BranchId is null))
                {
                    _logger.LogWarning(
                        "Checkout {CheckoutId} contains an order that cannot be expired atomically.",
                        order.CheckoutId);
                    continue;
                }

                var payment = await paymentRepository.GetByOrderIdAsync(
                    order.Id.Value,
                    cancellationToken);

                if (payment is null)
                {
                    // No payment record means no provider session was created.
                    // This also covers subscription-generated orders.
                    await ReleaseUnpaidCheckoutAsync(
                        checkoutOrders,
                        stockReleaseService,
                        cancellationToken);
                    continue;
                }

                if (payment.Status is PaymentStatus.Failed or PaymentStatus.Cancelled)
                {
                    await ReleaseUnpaidCheckoutAsync(
                        checkoutOrders,
                        stockReleaseService,
                        cancellationToken);
                    continue;
                }

                if (payment.Status != PaymentStatus.Pending)
                {
                    // Never release stock for a succeeded/refunded or otherwise
                    // non-pending payment merely because the order is stale.
                    _logger.LogWarning(
                        "Expired order {OrderId} has non-pending payment {PaymentId} in state {Status}; stock was retained.",
                        order.Id.Value,
                        payment.Id.Value,
                        payment.Status);
                    continue;
                }

                var paymentExpiresAt = payment.CheckoutExpiresAt
                    ?? payment.CreatedAt.Add(UnpaidOrderLifetime);

                if (paymentExpiresAt > now)
                    continue;

                if (string.IsNullOrWhiteSpace(payment.CheckoutToken))
                {
                    // Pending payment without a checkout token cannot have been
                    // paid through the provider checkout session.
                    var failed = payment.MarkAsFailed();
                    if (failed.IsFailure)
                    {
                        _logger.LogWarning(
                            "Could not fail session-less payment {PaymentId}: {Error}.",
                            payment.Id.Value,
                            failed.Error);
                        continue;
                    }

                    await ReleaseUnpaidCheckoutAsync(
                        checkoutOrders,
                        stockReleaseService,
                        cancellationToken);
                    continue;
                }

                if (payment.UpdatedAt.HasValue &&
                    payment.UpdatedAt.Value > now.Subtract(ProviderRetryDelay))
                {
                    continue;
                }

                var checkout = await paymentGateway.GetCheckoutResultAsync(
                    payment.CheckoutToken,
                    cancellationToken);

                if (!string.IsNullOrWhiteSpace(checkout.PaymentId) &&
                    string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
                {
                    var providerIdResult = payment.SetProviderPaymentId(checkout.PaymentId);
                    if (providerIdResult.IsFailure)
                    {
                        _logger.LogWarning(
                            "Could not persist provider payment ID for {PaymentId}: {Error}.",
                            payment.Id.Value,
                            providerIdResult.Error);
                        continue;
                    }

                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                if (checkout.VerificationStatus is
                        PaymentVerificationStatus.Pending or PaymentVerificationStatus.Unknown &&
                    !string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
                {
                    var paymentResult = await paymentGateway.GetPaymentResultAsync(
                        payment.ProviderPaymentId,
                        payment.Id.Value.ToString(),
                        cancellationToken);

                    if (paymentResult.VerificationStatus != PaymentVerificationStatus.Unknown)
                        checkout = paymentResult;
                }

                if (HasReferenceMismatch(checkout, payment.Id.Value, order))
                {
                    _logger.LogWarning(
                        "Payment references mismatch for expired order {OrderId}, payment {PaymentId}; stock was retained.",
                        order.Id.Value,
                        payment.Id.Value);
                    continue;
                }

                if (checkout.VerificationStatus is
                    PaymentVerificationStatus.Succeeded or PaymentVerificationStatus.Failed)
                {
                    var result = await confirmationService.ConfirmAsync(
                        payment,
                        payment.CheckoutToken,
                        cancellationToken,
                        checkout);

                    if (result.IsFailure)
                    {
                        _logger.LogWarning(
                            "Could not reconcile expired payment {PaymentId}: {Error}.",
                            payment.Id.Value,
                            result.Error);
                    }

                    continue;
                }

                if (checkout.VerificationStatus == PaymentVerificationStatus.Pending &&
                    string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
                {
                    // An expired 3DS initialization with no provider payment ID
                    // has no completed provider payment to capture.
                    var failed = payment.MarkAsFailed();
                    if (failed.IsSuccess)
                    {
                        await ReleaseUnpaidCheckoutAsync(
                            checkoutOrders,
                            stockReleaseService,
                            cancellationToken);
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Could not expire incomplete 3DS payment {PaymentId}: {Error}.",
                            payment.Id.Value,
                            failed.Error);
                    }

                    continue;
                }

                // Unknown provider responses and fraud-review Pending responses
                // are not proof of non-payment. Keep the reservation, record a
                // retry timestamp, and continue to newer orders in this cycle.
                var attempt = payment.RecordVerificationAttempt(now);
                if (attempt.IsSuccess)
                    await unitOfWork.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Payment {PaymentId} remains unresolved ({VerificationStatus}); it will be retried after {RetryDelay}.",
                    payment.Id.Value,
                    checkout.VerificationStatus,
                    ProviderRetryDelay);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to expire unpaid order {OrderId}.",
                    orderId);
            }
        }
    }

    private async Task ReleaseUnpaidCheckoutAsync(
        IReadOnlyCollection<Order> orders,
        OrderStockReleaseService stockReleaseService,
        CancellationToken cancellationToken)
    {
        var result = await stockReleaseService.ReleaseManyAsync(orders, cancellationToken);
        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Could not release stock for expired checkout: {Error}.",
                result.Error);
        }
        else
        {
            _logger.LogInformation(
                "Expired unpaid checkout and restored stock for {OrderCount} order(s).",
                orders.Count);
        }
    }

    private static bool HasReferenceMismatch(
        PaymentCheckoutResult checkout,
        Guid paymentId,
        Order order)
    {
        var expectedBasketId = (order.CheckoutId ?? order.Id.Value).ToString();

        return
            (!string.IsNullOrWhiteSpace(checkout.ConversationId) &&
             !string.Equals(
                 checkout.ConversationId,
                 paymentId.ToString(),
                 StringComparison.OrdinalIgnoreCase))
            ||
            (!string.IsNullOrWhiteSpace(checkout.BasketId) &&
             !string.Equals(
                 checkout.BasketId,
                 expectedBasketId,
                 StringComparison.OrdinalIgnoreCase));
    }
}

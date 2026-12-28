using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Payments.Events;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Common;
using eMarket.SharedKernel.Results;
using System.Text.Json;

namespace eMarket.Domain.Payments;

public sealed class Payment : AggregateRoot<PaymentId>
{
    private const decimal DefaultPlatformCommissionRate = 10m;

    private Payment()
    {
    }

    private Payment(
        PaymentId id,
        Guid? orderId,
        Money amount,
        PaymentMethod method,
        decimal platformCommissionRate,
        Guid? subscriptionId = null,
        Guid? purchaseOrderId = null)
    {
        Id = id;
        OrderId = orderId;
        SubscriptionId = subscriptionId;
        PurchaseOrderId = purchaseOrderId;
        Amount = amount;
        Method = method;

        PlatformCommissionRate = platformCommissionRate;

        PlatformCommissionAmount = Money.Create(
            decimal.Round(amount.Amount * platformCommissionRate / 100m, 2, MidpointRounding.AwayFromZero),
            amount.Currency);

        SellerAmount = Money.Create(
            decimal.Round(amount.Amount - PlatformCommissionAmount.Amount, 2, MidpointRounding.AwayFromZero),
            amount.Currency);

        Status = PaymentStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid? OrderId { get; private set; }

    public Guid? SubscriptionId { get; private set; }

    public Guid? PurchaseOrderId { get; private set; }

    public Money Amount { get; private set; } = default!;

    public decimal PlatformCommissionRate { get; private set; }

    public Money PlatformCommissionAmount { get; private set; } = default!;

    public Money SellerAmount { get; private set; } = default!;

    public PaymentStatus Status { get; private set; }

    public PaymentMethod Method { get; private set; }

    public string? Provider { get; private set; }

    public string? ProviderPaymentId { get; private set; }

    public string? ProviderTransactionsJson { get; private set; }

    public IReadOnlyList<PaymentTransactionReference> GetProviderTransactions()
    {
        if (string.IsNullOrWhiteSpace(ProviderTransactionsJson))
            return Array.Empty<PaymentTransactionReference>();

        try
        {
            var transactions = JsonSerializer.Deserialize<List<PaymentTransactionReference>>(
                ProviderTransactionsJson);
            return transactions ?? (IReadOnlyList<PaymentTransactionReference>)Array.Empty<PaymentTransactionReference>();
        }
        catch (JsonException)
        {
            return Array.Empty<PaymentTransactionReference>();
        }
    }

    public Result SetProviderTransactions(
        IReadOnlyCollection<PaymentTransactionReference> transactions)
    {
        if (Status != PaymentStatus.Pending)
            return Result.Failure(PaymentErrors.InvalidStatus);

        if (transactions is null || transactions.Count == 0 ||
            transactions.Any(x =>
                string.IsNullOrWhiteSpace(x.ItemId) ||
                string.IsNullOrWhiteSpace(x.PaymentTransactionId) ||
                x.Price <= 0 || x.PaidPrice <= 0) ||
            transactions.Select(x => x.PaymentTransactionId)
                .Distinct(StringComparer.Ordinal).Count() != transactions.Count)
        {
            return Result.Failure(PaymentErrors.InvalidProviderResponse);
        }

        var total = decimal.Round(
            transactions.Sum(x => x.Price), 2, MidpointRounding.AwayFromZero);
        if (total != decimal.Round(Amount.Amount, 2, MidpointRounding.AwayFromZero))
            return Result.Failure(PaymentErrors.InvalidProviderResponse);

        ProviderTransactionsJson = JsonSerializer.Serialize(transactions);
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }
    public string? CheckoutToken { get; private set; }

    public DateTime? CheckoutExpiresAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    // Subscription payment
    public static Result<Payment> Create(
        Guid? orderId,
        Guid? subscriptionId,
        Money amount,
        PaymentMethod method)
    {
        return Create(
            orderId,
            subscriptionId,
            amount,
            method,
            DefaultPlatformCommissionRate);
    }

    // Subscription payment with custom commission
    public static Result<Payment> Create(
        Guid? orderId,
        Guid? subscriptionId,
        Money amount,
        PaymentMethod method,
        decimal platformCommissionRate,
        Guid? purchaseOrderId = null)
    {
        if ((orderId.HasValue ? 1 : 0) + (subscriptionId.HasValue ? 1 : 0) +
            (purchaseOrderId.HasValue ? 1 : 0) != 1)
        {
            return Result<Payment>.Failure(
                PaymentErrors.InvalidPaymentReference);
        }
        if (amount.Amount <= 0)
        {
            return Result<Payment>.Failure(
                PaymentErrors.InvalidAmount);
        }

        if (platformCommissionRate < 0 ||
            platformCommissionRate > 100)
        {
            return Result<Payment>.Failure(
                new Error(
                    "Payment.InvalidCommissionRate",
                    "Platform commission rate must be between 0 and 100."));
        }

        var payment = new Payment(
            PaymentId.New(),
            orderId,
            amount,
            method,
            platformCommissionRate,
            subscriptionId,
            purchaseOrderId);

        payment.AddDomainEvent(
            new PaymentCreatedDomainEvent(
                payment.Id));

        return Result<Payment>.Success(payment);
    }

    // Existing Order payment overload
    public static Result<Payment> Create(
        Guid? orderId,
        Money amount,
        PaymentMethod method,
        decimal platformCommissionRate)
    {

        return Create(
            orderId,
            null,
            amount,
            method,
            platformCommissionRate);
    }


    public static Result<Payment> CreateForPurchaseOrder(
        Guid purchaseOrderId,
        Money amount,
        PaymentMethod method,
        decimal platformCommissionRate)
    {
        if (purchaseOrderId == Guid.Empty)
            return Result<Payment>.Failure(PaymentErrors.InvalidPaymentReference);

        return Create(
            null,
            null,
            amount,
            method,
            platformCommissionRate,
            purchaseOrderId);
    }

    public Result MarkAsSucceeded(
     string provider,
     string providerPaymentId)
    {
        if (Status == PaymentStatus.Succeeded)
        {
            return Result.Success();
        }

        if (Status != PaymentStatus.Pending)
        {
            return Result.Failure(PaymentErrors.InvalidStatus);
        }

        if (string.IsNullOrWhiteSpace(provider) ||
            string.IsNullOrWhiteSpace(providerPaymentId))
        {
            return Result.Failure(PaymentErrors.InvalidProviderResponse);
        }

        Status = PaymentStatus.Succeeded;
        Provider = provider;
        ProviderPaymentId = providerPaymentId;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new PaymentSucceededDomainEvent(
                Id,
                OrderId,
                SubscriptionId,
                PurchaseOrderId));

        return Result.Success();
    }

    public Result MarkAsFailed()
    {
        if (Status == PaymentStatus.Failed)
        {
            return Result.Success();
        }

        if (Status != PaymentStatus.Pending)
        {
            return Result.Failure(
                PaymentErrors.InvalidStatus);
        }

        Status = PaymentStatus.Failed;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new PaymentFailedDomainEvent(
                Id,
                OrderId,
                SubscriptionId));

        return Result.Success();
    }
    public Result SetCheckoutSession(
    string token,
    DateTime expiresAt)
    {
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure(PaymentErrors.InvalidProviderResponse);

        if (Status != PaymentStatus.Pending)
            return Result.Failure(PaymentErrors.InvalidStatus);

        CheckoutToken = token;
        CheckoutExpiresAt = expiresAt;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result SetProviderPaymentId(string providerPaymentId)
    {
        if (string.IsNullOrWhiteSpace(providerPaymentId))
            return Result.Failure(PaymentErrors.InvalidProviderResponse);

        if (Status != PaymentStatus.Pending)
            return Result.Failure(PaymentErrors.InvalidStatus);

        if (!string.IsNullOrWhiteSpace(ProviderPaymentId) &&
            ProviderPaymentId != providerPaymentId)
        {
            return Result.Failure(PaymentErrors.InvalidProviderResponse);
        }

        ProviderPaymentId = providerPaymentId;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }

    public Result RecordVerificationAttempt(DateTime attemptedAtUtc)
    {
        if (Status != PaymentStatus.Pending)
            return Result.Failure(PaymentErrors.InvalidStatus);

        if (attemptedAtUtc == default)
            return Result.Failure(PaymentErrors.InvalidProviderResponse);

        UpdatedAt = DateTime.SpecifyKind(attemptedAtUtc, DateTimeKind.Utc);
        return Result.Success();
    }
}

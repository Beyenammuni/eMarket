using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Payments.Events;
using eMarket.Domain.Procurement;
using eMarket.Domain.Common;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Common;
using eMarket.SharedKernel.Results;
using System.Text.Json;

namespace eMarket.Domain.Payments;

public sealed class Payment : AggregateRoot<PaymentId>
{
    private readonly List<PaymentAllocation> _allocations = new();
    public IReadOnlyCollection<PaymentAllocation> Allocations => _allocations.AsReadOnly();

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
        Guid? purchaseOrderId = null,
        SupplierPurchaseOrder? allocation = null)
    {
        Id = id;
        OrderId = orderId;
        SubscriptionId = subscriptionId;
        PurchaseOrderId = purchaseOrderId;
        Amount = amount;
        Method = method;

        PlatformCommissionRate = platformCommissionRate;

        PlatformCommissionAmount = Money.Create(
            allocation?.PlatformCommissionAmount ??
                decimal.Round(amount.Amount * platformCommissionRate / 100m, 2, MidpointRounding.AwayFromZero),
            amount.Currency);

        SellerAmount = Money.Create(
            allocation?.SupplierPayableAmount ??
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

    // Null identifies legacy payments; never reconstruct from current merchant rates.
    public string? CommissionSnapshotJson { get; private set; }
    public DateTime? CommissionSnapshotCreatedAtUtc { get; private set; }

    // The current persisted contract is an unversioned array. Versioning is deferred.
    public Result<IReadOnlyList<CommissionSnapshotLine>> GetCommissionSnapshot()
    {
        if (CommissionSnapshotJson is null && CommissionSnapshotCreatedAtUtc is null)
            return Result<IReadOnlyList<CommissionSnapshotLine>>.Failure(new Error(
                "Payment.MissingCommissionSnapshot", "Original commission snapshot is missing; reconciliation required."));

        if (CommissionSnapshotJson is null || !ValidateCommissionSnapshotTimestamp(CommissionSnapshotCreatedAtUtc))
            return Result<IReadOnlyList<CommissionSnapshotLine>>.Failure(InvalidCommissionSnapshot);

        try
        {
            using var document = JsonDocument.Parse(CommissionSnapshotJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array ||
                document.RootElement.EnumerateArray().Any(line => !HasRequiredSnapshotFields(line)))
                return Result<IReadOnlyList<CommissionSnapshotLine>>.Failure(InvalidCommissionSnapshot);

            var lines = JsonSerializer.Deserialize<CommissionSnapshotLine[]>(CommissionSnapshotJson);
            return ValidateCommissionSnapshot(lines) &&
                (_allocations.Count == 0 || (_allocations.Count == lines!.Length &&
                    lines.All(line => _allocations.Any(a => a.Matches(Id, line)))))
                ? Result<IReadOnlyList<CommissionSnapshotLine>>.Success(Array.AsReadOnly(lines!))
                : Result<IReadOnlyList<CommissionSnapshotLine>>.Failure(InvalidCommissionSnapshot);
        }
        catch (JsonException)
        {
            return Result<IReadOnlyList<CommissionSnapshotLine>>.Failure(InvalidCommissionSnapshot);
        }
    }

    private static readonly Error InvalidCommissionSnapshot = new(
        "Payment.InvalidCommissionSnapshot", "Commission snapshot is invalid or does not reconcile; reconciliation required.");

    // Require even zero-valued fields and the explicit nullable delivery identity.
    // Otherwise System.Text.Json can silently substitute default constructor values.
    private static bool HasRequiredSnapshotFields(JsonElement line)
    {
        if (line.ValueKind != JsonValueKind.Object)
            return false;

        var names = line.EnumerateObject().Select(property => property.Name).ToArray();
        return names.Distinct(StringComparer.Ordinal).Count() == names.Length &&
            new[] { nameof(CommissionSnapshotLine.OrderId), nameof(CommissionSnapshotLine.BusinessId),
                nameof(CommissionSnapshotLine.OrderItemId), nameof(CommissionSnapshotLine.ProviderBasketItemId),
                nameof(CommissionSnapshotLine.GrossAmount), nameof(CommissionSnapshotLine.OriginalCommissionRate),
                nameof(CommissionSnapshotLine.CommissionAmount), nameof(CommissionSnapshotLine.SellerAmount),
                nameof(CommissionSnapshotLine.Currency) }.All(name => names.Contains(name, StringComparer.Ordinal));
    }

    public Result SetCommissionSnapshot(IReadOnlyCollection<CommissionSnapshotLine> lines)
    {
        if (CommissionSnapshotJson is not null || CommissionSnapshotCreatedAtUtc is not null ||
            Status != PaymentStatus.Pending || lines is null)
            return Result.Failure(InvalidCommissionSnapshot);

        var copy = lines.ToArray();
        if (!ValidateCommissionSnapshot(copy))
            return Result.Failure(InvalidCommissionSnapshot);

        var timestamp = DateTime.UtcNow;
        if (!ValidateCommissionSnapshotTimestamp(timestamp))
            return Result.Failure(InvalidCommissionSnapshot);

        _allocations.AddRange(copy.Select(line => PaymentAllocation.FromSnapshot(Id, line)));
        CommissionSnapshotJson = JsonSerializer.Serialize(copy);
        CommissionSnapshotCreatedAtUtc = timestamp;
        return Result.Success();
    }

    // SQL Server datetime2 does not preserve DateTime.Kind. Unspecified values
    // materialized from UTC columns retain their UTC wall-clock ticks.
    private bool ValidateCommissionSnapshotTimestamp(DateTime? timestamp) =>
        timestamp.HasValue && timestamp.Value.Kind != DateTimeKind.Local &&
        CreatedAt.Kind != DateTimeKind.Local && timestamp.Value >= CreatedAt;

    private bool ValidateCommissionSnapshot(IReadOnlyCollection<CommissionSnapshotLine>? lines)
    {
        if (!OrderId.HasValue || OrderId.Value == Guid.Empty || lines is null || lines.Count == 0 ||
            lines.Any(x => x is null) || !Enum.IsDefined(Amount.Currency) ||
            Amount.Amount <= 0 || PlatformCommissionAmount.Currency != Amount.Currency ||
            SellerAmount.Currency != Amount.Currency)
            return false;

        try
        {
            return lines.Any(x => x.OrderId == OrderId.Value) &&
                !lines.GroupBy(x => (x.OrderId, x.OrderItemId)).Any(g => g.Count() != 1) &&
                !lines.Where(x => x.OrderItemId.HasValue).GroupBy(x => x.OrderItemId).Any(g => g.Count() != 1) &&
                !lines.GroupBy(x => x.OrderId).Any(g => g.Select(x => x.BusinessId).Distinct().Count() != 1) &&
                !lines.Any(x => x.OrderId == Guid.Empty || x.BusinessId == Guid.Empty ||
                    x.OrderItemId == Guid.Empty || x.ProviderBasketItemId == Guid.Empty ||
                    (!x.OrderItemId.HasValue && (x.ProviderBasketItemId != x.OrderId || x.GrossAmount <= 0)) ||
                    decimal.Round(x.GrossAmount, 2, MidpointRounding.AwayFromZero) != x.GrossAmount ||
                    decimal.Round(x.OriginalCommissionRate, 2, MidpointRounding.AwayFromZero) != x.OriginalCommissionRate ||
                    !Enum.IsDefined(x.Currency) || x.Currency != Amount.Currency || x.GrossAmount < 0 ||
                    x.CommissionAmount < 0 || x.SellerAmount < 0 ||
                    x.GrossAmount != x.CommissionAmount + x.SellerAmount ||
                    x.OriginalCommissionRate < 0 || x.OriginalCommissionRate > 100 ||
                    x.SellerAmount != decimal.Round(x.GrossAmount * (1m - x.OriginalCommissionRate / 100m), 2, MidpointRounding.AwayFromZero)) &&
                lines.Sum(x => x.GrossAmount) == Amount.Amount &&
                lines.Sum(x => x.CommissionAmount) == PlatformCommissionAmount.Amount &&
                lines.Sum(x => x.SellerAmount) == SellerAmount.Amount;
        }
        catch (OverflowException)
        {
            return false;
        }
    }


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


    public static Result<Payment> CreateForPurchaseOrder(SupplierPurchaseOrder order, PaymentMethod method)
    {
        if (order is null || order.Id == Guid.Empty)
            return Result<Payment>.Failure(PaymentErrors.InvalidPaymentReference);
        if (order.Status != SupplierPurchaseOrderStatus.Received || order.PaymentConfirmedAtUtc.HasValue)
            return Result<Payment>.Failure(PaymentErrors.InvalidStatus);
        if (!Enum.TryParse<Currency>(order.Currency, out var currency) ||
            !Enum.IsDefined(currency) || currency.ToString() != order.Currency ||
            !order.HasValidPaymentAllocation())
            return Result<Payment>.Failure(new Error("Payment.InvalidPurchaseOrderAllocation",
                "The purchase order currency or financial allocation is invalid."));

        var payment = new Payment(PaymentId.New(), null, Money.Create(order.ReceivedAmount, currency),
            method, order.CommissionRateSnapshot, purchaseOrderId: order.Id, allocation: order);
        payment._allocations.Add(PaymentAllocation.FromPurchase(payment.Id, order));
        payment.AddDomainEvent(new PaymentCreatedDomainEvent(payment.Id));
        return Result<Payment>.Success(payment);
    }

    public bool MatchesPurchaseOrder(SupplierPurchaseOrder order) =>
        PurchaseOrderId == order.Id && OrderId is null && SubscriptionId is null &&
        order.HasValidPaymentAllocation() && Amount.Currency.ToString() == order.Currency &&
        PlatformCommissionAmount.Currency == Amount.Currency && SellerAmount.Currency == Amount.Currency &&
        Amount.Amount == order.ReceivedAmount && PlatformCommissionRate == order.CommissionRateSnapshot &&
        PlatformCommissionAmount.Amount == order.PlatformCommissionAmount &&
        SellerAmount.Amount == order.SupplierPayableAmount &&
        (_allocations.Count == 0 || (_allocations.Count == 1 && _allocations[0].Matches(Id, order)));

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

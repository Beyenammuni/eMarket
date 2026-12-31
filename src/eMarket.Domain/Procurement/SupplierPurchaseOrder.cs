using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;

namespace eMarket.Domain.Procurement;

public enum SupplierPurchaseOrderStatus
{
    Submitted = 1,
    Accepted = 2,
    Rejected = 3,
    PartiallyReceived = 4,
    Received = 5,
    Cancelled = 6
}

public sealed class SupplierPurchaseOrder
{
    private SupplierPurchaseOrder() { }

    private SupplierPurchaseOrder(
        Guid id, BusinessId buyerBusinessId, BranchId destinationBranchId,
        BusinessId supplierBusinessId, Guid supplyOfferId, Guid commissionPolicyId, ProductId productId, Guid? variantId,
        int orderedUnits, decimal unitPrice, string currency, decimal commissionRate,
        DateTime nowUtc, int leadTimeDays)
    {
        Id = id;
        BuyerBusinessId = buyerBusinessId;
        DestinationBranchId = destinationBranchId;
        SupplierBusinessId = supplierBusinessId;
        SupplyOfferId = supplyOfferId;
        CommissionPolicyId = commissionPolicyId;
        ProductId = productId;
        VariantId = variantId;
        OrderedUnits = orderedUnits;
        ReceivedUnits = 0;
        UnitPriceSnapshot = unitPrice;
        Currency = currency;
        CommissionRateSnapshot = commissionRate;
        OrderedAmount = decimal.Round(orderedUnits * unitPrice, 2, MidpointRounding.AwayFromZero);
        ReceivedAmount = 0m;
        PlatformCommissionAmount = 0m;
        SupplierPayableAmount = 0m;
        Status = SupplierPurchaseOrderStatus.Submitted;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        ExpectedArrivalAtUtc = nowUtc.AddDays(leadTimeDays);
    }

    public Guid Id { get; private set; }
    public BusinessId BuyerBusinessId { get; private set; } = default!;
    public BranchId DestinationBranchId { get; private set; } = default!;
    public BusinessId SupplierBusinessId { get; private set; } = default!;
    public Guid SupplyOfferId { get; private set; }
    public Guid CommissionPolicyId { get; private set; }
    public ProductId ProductId { get; private set; } = default!;
    public Guid? VariantId { get; private set; }
    public int OrderedUnits { get; private set; }
    public int ReceivedUnits { get; private set; }
    public int OutstandingUnits => OrderedUnits - ReceivedUnits;
    public decimal UnitPriceSnapshot { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal OrderedAmount { get; private set; }
    public decimal ReceivedAmount { get; private set; }
    public decimal CommissionRateSnapshot { get; private set; }
    public decimal PlatformCommissionAmount { get; private set; }
    public decimal SupplierPayableAmount { get; private set; }
    public SupplierPurchaseOrderStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime ExpectedArrivalAtUtc { get; private set; }
    public DateTime? SupplierCommittedArrivalAtUtc { get; private set; }
    public int EtaRevision { get; private set; }
    public DateTime? AcceptedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? PaymentConfirmedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static SupplierPurchaseOrder Submit(
        BusinessId buyerBusinessId, BranchId destinationBranchId,
        BusinessId supplierBusinessId, Guid supplyOfferId, Guid commissionPolicyId, ProductId productId,
        int orderedUnits, decimal unitPrice, string currency,
        decimal commissionRate, DateTime nowUtc, Guid? variantId = null, int leadTimeDays = 0)
    {
        ArgumentNullException.ThrowIfNull(buyerBusinessId);
        ArgumentNullException.ThrowIfNull(destinationBranchId);
        ArgumentNullException.ThrowIfNull(supplierBusinessId);
        ArgumentNullException.ThrowIfNull(productId);
        if (variantId == Guid.Empty) throw new ArgumentException("Variant ID cannot be empty.", nameof(variantId));
        if (buyerBusinessId == supplierBusinessId)
            throw new ArgumentException("A business cannot procure from itself.");
        if (supplyOfferId == Guid.Empty) throw new ArgumentException("A valid supply offer is required.");
        if (commissionPolicyId == Guid.Empty) throw new ArgumentException("A valid B2B commission policy is required.");
        if (orderedUnits <= 0) throw new ArgumentOutOfRangeException(nameof(orderedUnits));
        if (unitPrice <= 0) throw new ArgumentOutOfRangeException(nameof(unitPrice));
        if (commissionRate < 0 || commissionRate > 100) throw new ArgumentOutOfRangeException(nameof(commissionRate));
        if (string.IsNullOrWhiteSpace(currency) || currency.Length > 10) throw new ArgumentException("A valid currency is required.");
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.");
        if (leadTimeDays < 0 || leadTimeDays > 365) throw new ArgumentOutOfRangeException(nameof(leadTimeDays));
        return new SupplierPurchaseOrder(Guid.NewGuid(), buyerBusinessId, destinationBranchId,
            supplierBusinessId, supplyOfferId, commissionPolicyId, productId, variantId, orderedUnits, unitPrice,
            currency.Trim().ToUpperInvariant(), commissionRate, nowUtc, leadTimeDays);
    }

    public void Accept(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SupplierPurchaseOrderStatus.Submitted)
            throw new InvalidOperationException("Only submitted purchase orders can be accepted.");
        Status = SupplierPurchaseOrderStatus.Accepted;
        AcceptedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Reject(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SupplierPurchaseOrderStatus.Submitted)
            throw new InvalidOperationException("Only submitted purchase orders can be rejected.");
        Status = SupplierPurchaseOrderStatus.Rejected;
        UpdatedAtUtc = nowUtc;
    }

    public int UpdateSupplierCommittedArrival(DateTime committedArrivalAtUtc, DateTime nowUtc)
    {
        EnsureUtc(committedArrivalAtUtc);
        EnsureUtc(nowUtc);
        if (Status is not (SupplierPurchaseOrderStatus.Accepted or SupplierPurchaseOrderStatus.PartiallyReceived))
            throw new InvalidOperationException("A supplier ETA can only be updated for an accepted or partially received purchase order.");
        if (EtaRevision == 0 && ReceivedUnits > 0)
            throw new InvalidOperationException("The initial supplier ETA must be recorded before the first receipt.");
        if (committedArrivalAtUtc < nowUtc)
            throw new ArgumentException("A supplier ETA must be in the future.", nameof(committedArrivalAtUtc));
        if (SupplierCommittedArrivalAtUtc == committedArrivalAtUtc)
            throw new InvalidOperationException("The supplier ETA is unchanged.");
        SupplierCommittedArrivalAtUtc = committedArrivalAtUtc;
        EtaRevision = checked(EtaRevision + 1);
        UpdatedAtUtc = nowUtc;
        return EtaRevision;
    }

    public bool HasValidPaymentAllocation()
    {
        static bool IsMoney(decimal value) =>
            value is >= 0m and <= 9999999999999999.99m && decimal.Round(value, 2) == value;

        return Id != Guid.Empty && SupplierBusinessId is not null && SupplierBusinessId.Value != Guid.Empty &&
            SupplierBusinessId != BuyerBusinessId && ProductId is not null && ProductId.Value != Guid.Empty &&
            ReceivedUnits > 0 && ReceivedUnits == OrderedUnits &&
            IsMoney(UnitPriceSnapshot) && IsMoney(ReceivedAmount) && ReceivedAmount > 0m &&
            ReceivedAmount == UnitPriceSnapshot * ReceivedUnits && ReceivedAmount == OrderedAmount &&
            IsMoney(CommissionRateSnapshot) && CommissionRateSnapshot <= 100m &&
            IsMoney(PlatformCommissionAmount) && IsMoney(SupplierPayableAmount) &&
            ReceivedAmount == PlatformCommissionAmount + SupplierPayableAmount &&
            PlatformCommissionAmount == CommissionOnReceipt(ReceivedAmount);
    }

    private decimal CommissionOnReceipt(decimal gross) =>
        decimal.Round(gross * CommissionRateSnapshot / 100m, 2, MidpointRounding.AwayFromZero);

    public void RecordReceipt(int quantity, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status is not (SupplierPurchaseOrderStatus.Accepted or SupplierPurchaseOrderStatus.PartiallyReceived))
            throw new InvalidOperationException("The supplier must accept the purchase order before receipt.");
        if (quantity <= 0 || quantity > OutstandingUnits)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Received quantity must be positive and cannot exceed the outstanding quantity.");

        ReceivedUnits = checked(ReceivedUnits + quantity);
        ReceivedAmount = decimal.Round(ReceivedUnits * UnitPriceSnapshot, 2, MidpointRounding.AwayFromZero);
        PlatformCommissionAmount = CommissionOnReceipt(ReceivedAmount);
        SupplierPayableAmount = ReceivedAmount - PlatformCommissionAmount;
        Status = ReceivedUnits == OrderedUnits
            ? SupplierPurchaseOrderStatus.Received
            : SupplierPurchaseOrderStatus.PartiallyReceived;
        if (Status == SupplierPurchaseOrderStatus.Received)
            CompletedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Cancel(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status is SupplierPurchaseOrderStatus.Rejected or SupplierPurchaseOrderStatus.Received or SupplierPurchaseOrderStatus.Cancelled)
            throw new InvalidOperationException("This purchase order cannot be cancelled in its current state.");
        if (PaymentConfirmedAtUtc.HasValue)
            throw new InvalidOperationException("A paid purchase order requires a refund workflow and cannot be cancelled directly.");
        Status = SupplierPurchaseOrderStatus.Cancelled;
        UpdatedAtUtc = nowUtc;
    }

    public void ConfirmPayment(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SupplierPurchaseOrderStatus.Received)
            throw new InvalidOperationException("Payment can only be confirmed after the full purchase order has been received.");
        if (PaymentConfirmedAtUtc.HasValue)
            throw new InvalidOperationException("Payment has already been confirmed.");
        PaymentConfirmedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.");
    }
}

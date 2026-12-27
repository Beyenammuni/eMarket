namespace eMarket.Domain.Procurement;

/// <summary>
/// Immutable audit record for one supplier delivery receipt. The idempotency key
/// is scoped to a purchase order so a retried HTTP request cannot add stock twice.
/// </summary>
public sealed class SupplierPurchaseOrderReceipt
{
    private SupplierPurchaseOrderReceipt() { }

    private SupplierPurchaseOrderReceipt(
        Guid id, Guid purchaseOrderId, Guid inventoryLotId, string idempotencyKey,
        int quantity, string lotCode, DateOnly? expiryDate, string? storageCondition,
        DateTime receivedAtUtc)
    {
        Id = id;
        SupplierPurchaseOrderId = purchaseOrderId;
        InventoryLotId = inventoryLotId;
        IdempotencyKey = idempotencyKey;
        Quantity = quantity;
        LotCode = lotCode;
        ExpiryDate = expiryDate;
        StorageCondition = storageCondition;
        ReceivedAtUtc = receivedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid SupplierPurchaseOrderId { get; private set; }
    public Guid InventoryLotId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public string LotCode { get; private set; } = string.Empty;
    public DateOnly? ExpiryDate { get; private set; }
    public string? StorageCondition { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }

    public static SupplierPurchaseOrderReceipt Record(
        Guid purchaseOrderId, Guid inventoryLotId, string idempotencyKey,
        int quantity, string lotCode, DateOnly? expiryDate,
        string? storageCondition, DateTime receivedAtUtc)
    {
        if (purchaseOrderId == Guid.Empty) throw new ArgumentException("A purchase order is required.", nameof(purchaseOrderId));
        if (inventoryLotId == Guid.Empty) throw new ArgumentException("An inventory lot is required.", nameof(inventoryLotId));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 120)
            throw new ArgumentException("An idempotency key between 1 and 120 characters is required.", nameof(idempotencyKey));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (string.IsNullOrWhiteSpace(lotCode) || lotCode.Trim().Length > 100)
            throw new ArgumentException("A lot code between 1 and 100 characters is required.", nameof(lotCode));
        if (storageCondition is { } storageValue && storageValue.Trim().Length > 500)
            throw new ArgumentException("Storage condition cannot exceed 500 characters.", nameof(storageCondition));
        if (receivedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Receipt timestamp must be UTC.", nameof(receivedAtUtc));
        if (expiryDate.HasValue && expiryDate.Value < DateOnly.FromDateTime(receivedAtUtc))
            throw new ArgumentException("Expiry date cannot be before the receipt date.", nameof(expiryDate));

        return new SupplierPurchaseOrderReceipt(
            Guid.NewGuid(), purchaseOrderId, inventoryLotId, idempotencyKey.Trim(),
            quantity, lotCode.Trim(), expiryDate,
            string.IsNullOrWhiteSpace(storageCondition) ? null : storageCondition.Trim(),
            receivedAtUtc);
    }

    public bool MatchesRequest(int quantity, string lotCode, DateOnly? expiryDate, string? storageCondition) =>
        Quantity == quantity &&
        string.Equals(LotCode, lotCode.Trim(), StringComparison.Ordinal) &&
        ExpiryDate == expiryDate &&
        string.Equals(StorageCondition, string.IsNullOrWhiteSpace(storageCondition) ? null : storageCondition.Trim(), StringComparison.Ordinal);
}

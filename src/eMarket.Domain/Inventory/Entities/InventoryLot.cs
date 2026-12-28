using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;

namespace eMarket.Domain.Inventory.Entities;

public sealed class InventoryLot
{
    private InventoryLot() { }

    private InventoryLot(Guid id, BranchId branchId, ProductId productId, Guid? variantId,
        string lotCode, DateTime receivedAtUtc, DateOnly? expiryDate, int quantityReceived,
        string? storageCondition,
        decimal? unitCost,
        string? costCurrency)
    {
        Id = id;
        BranchId = branchId;
        ProductId = productId;
        VariantId = variantId;
        LotCode = lotCode;
        ReceivedAtUtc = receivedAtUtc;
        ExpiryDate = expiryDate;
        QuantityReceived = quantityReceived;
        QuantityRemaining = quantityReceived;
        ReservedQuantity = 0;
        StorageCondition = storageCondition;
        UnitCost = unitCost;
        CostCurrency = costCurrency;
        IsBlocked = false;
        CreatedAtUtc = receivedAtUtc;
        UpdatedAtUtc = receivedAtUtc;
    }

    public Guid Id { get; private set; }
    public BranchId BranchId { get; private set; } = default!;
    public ProductId ProductId { get; private set; } = default!;
    public Guid? VariantId { get; private set; }
    public string LotCode { get; private set; } = string.Empty;
    public DateTime ReceivedAtUtc { get; private set; }
    public DateOnly? ExpiryDate { get; private set; }
    public int QuantityReceived { get; private set; }
    public int QuantityRemaining { get; private set; }
    public int ReservedQuantity { get; private set; }
    public string? StorageCondition { get; private set; }
    public decimal? UnitCost { get; private set; }
    public string? CostCurrency { get; private set; }
    public DateTime? StorageVerifiedAtUtc { get; private set; }
    public bool IsBlocked { get; private set; }
    public string? BlockReason { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public int AvailableQuantity => QuantityRemaining - ReservedQuantity;
    public bool IsEligibleForRecommendation(DateOnly asOfDate, int minimumRemainingShelfLifeDays) =>
        !IsBlocked && StorageVerifiedAtUtc.HasValue && AvailableQuantity > 0 &&
        (!ExpiryDate.HasValue || ExpiryDate.Value >= asOfDate.AddDays(minimumRemainingShelfLifeDays));

    public static InventoryLot Receive(BranchId branchId, ProductId productId, Guid? variantId,
        string lotCode, DateTime receivedAtUtc, DateOnly? expiryDate, int quantity, string? storageCondition,
        decimal? unitCost = null, string? costCurrency = null)
    {
        ArgumentNullException.ThrowIfNull(branchId);
        ArgumentNullException.ThrowIfNull(productId);
        if (string.IsNullOrWhiteSpace(lotCode) || lotCode.Length > 100)
            throw new ArgumentException("A lot code between 1 and 100 characters is required.", nameof(lotCode));
        if (receivedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Receipt timestamp must be UTC.", nameof(receivedAtUtc));
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        if (expiryDate.HasValue && expiryDate.Value < DateOnly.FromDateTime(receivedAtUtc))
            throw new ArgumentException("Expiry date cannot be before the receipt date.", nameof(expiryDate));
        if (unitCost.HasValue && unitCost.Value < 0m)
            throw new ArgumentOutOfRangeException(nameof(unitCost));
        if (unitCost.HasValue && (string.IsNullOrWhiteSpace(costCurrency) || costCurrency.Trim().Length != 3))
            throw new ArgumentException("A three-letter currency is required when unit cost is supplied.", nameof(costCurrency));
        if (!unitCost.HasValue && !string.IsNullOrWhiteSpace(costCurrency))
            throw new ArgumentException("Cost currency cannot be supplied without a unit cost.", nameof(costCurrency));

        return new InventoryLot(Guid.NewGuid(), branchId, productId, variantId,
            lotCode.Trim(), receivedAtUtc, expiryDate, quantity, storageCondition?.Trim(),
            unitCost, unitCost.HasValue ? costCurrency!.Trim().ToUpperInvariant() : null);
    }

    public void VerifyStorage(string? verificationNote, DateTime verifiedAtUtc)
    {
        if (verifiedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Verification timestamp must be UTC.", nameof(verifiedAtUtc));
        if (IsBlocked)
            throw new InvalidOperationException("A blocked lot cannot be verified for sale.");
        StorageCondition = string.IsNullOrWhiteSpace(verificationNote) ? StorageCondition : verificationNote.Trim();
        StorageVerifiedAtUtc = verifiedAtUtc;
        UpdatedAtUtc = verifiedAtUtc;
    }

    public void Block(string reason, DateTime blockedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            throw new ArgumentException("A block reason is required (maximum 500 characters).", nameof(reason));
        if (blockedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Block timestamp must be UTC.", nameof(blockedAtUtc));
        IsBlocked = true;
        BlockReason = reason.Trim();
        StorageVerifiedAtUtc = null;
        UpdatedAtUtc = blockedAtUtc;
    }

    public void ConsumeForOrder(int quantity, DateOnly asOfDate, DateTime atUtc)
    {
        if (atUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Order timestamp must be UTC.", nameof(atUtc));
        if (!IsEligibleForRecommendation(asOfDate, 0))
            throw new InvalidOperationException("Lot is not eligible for order fulfillment.");
        if (quantity <= 0 || quantity > AvailableQuantity)
            throw new InvalidOperationException("Lot has insufficient available quantity.");
        QuantityRemaining -= quantity;
        UpdatedAtUtc = atUtc;
    }

    public void RestoreConsumedQuantity(int quantity, DateTime atUtc)
    {
        if (atUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Restoration timestamp must be UTC.", nameof(atUtc));
        if (quantity <= 0 || QuantityRemaining + quantity > QuantityReceived)
            throw new InvalidOperationException("Restored quantity exceeds the original lot receipt.");
        QuantityRemaining = checked(QuantityRemaining + quantity);
        UpdatedAtUtc = atUtc;
    }

    public void RemoveAvailableQuantity(int quantity, DateTime atUtc)
    {
        if (atUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Adjustment timestamp must be UTC.", nameof(atUtc));
        if (quantity <= 0 || quantity > AvailableQuantity)
            throw new InvalidOperationException("Adjustment exceeds the lot's available quantity.");

        QuantityRemaining -= quantity;
        UpdatedAtUtc = atUtc;
    }

    public void Reserve(int quantity, DateTime atUtc)
    {
        if (quantity <= 0 || quantity > AvailableQuantity)
            throw new InvalidOperationException("Lot has insufficient available quantity.");
        if (IsBlocked || !StorageVerifiedAtUtc.HasValue)
            throw new InvalidOperationException("Lot is not eligible for reservation.");
        ReservedQuantity = checked(ReservedQuantity + quantity);
        UpdatedAtUtc = atUtc;
    }

    public void ReleaseReservation(int quantity, DateTime atUtc)
    {
        if (quantity <= 0 || quantity > ReservedQuantity)
            throw new InvalidOperationException("Invalid lot reservation release quantity.");
        ReservedQuantity -= quantity;
        UpdatedAtUtc = atUtc;
    }

    public void FulfillReservation(int quantity, DateTime atUtc)
    {
        if (quantity <= 0 || quantity > ReservedQuantity)
            throw new InvalidOperationException("Invalid lot fulfillment quantity.");
        QuantityRemaining -= quantity;
        ReservedQuantity -= quantity;
        UpdatedAtUtc = atUtc;
    }
}

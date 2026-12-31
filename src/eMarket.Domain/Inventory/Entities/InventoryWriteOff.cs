namespace eMarket.Domain.Inventory.Entities;

/// <summary>
/// Durable idempotency and audit record for an inventory lot write-off.
/// RequestId is unique within a business and is enforced by the database.
/// </summary>
public sealed class InventoryWriteOff
{
    private InventoryWriteOff() { }

    private InventoryWriteOff(
        Guid id,
        Guid businessId,
        Guid requestId,
        Guid branchId,
        Guid inventoryLotId,
        Guid productId,
        Guid? variantId,
        Guid actorUserId,
        int quantity,
        int reason,
        string? note,
        DateTime createdAtUtc)
    {
        Id = id;
        BusinessId = businessId;
        RequestId = requestId;
        BranchId = branchId;
        InventoryLotId = inventoryLotId;
        ProductId = productId;
        VariantId = variantId;
        ActorUserId = actorUserId;
        Quantity = quantity;
        Reason = reason;
        Note = note;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid InventoryLotId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public int Quantity { get; private set; }
    public int Reason { get; private set; }
    public string? Note { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static InventoryWriteOff Create(
        Guid businessId,
        Guid requestId,
        Guid branchId,
        Guid inventoryLotId,
        Guid productId,
        Guid? variantId,
        Guid actorUserId,
        int quantity,
        int reason,
        string? note,
        DateTime createdAtUtc)
    {
        if (businessId == Guid.Empty || requestId == Guid.Empty ||
            branchId == Guid.Empty || inventoryLotId == Guid.Empty ||
            productId == Guid.Empty || actorUserId == Guid.Empty)
            throw new ArgumentException("Write-off identifiers must be valid.");
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        if (reason is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(reason));
        if (note is { Length: > 500 })
            throw new ArgumentException("The note cannot exceed 500 characters.", nameof(note));
        if (createdAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Write-off timestamp must be UTC.", nameof(createdAtUtc));

        return new InventoryWriteOff(
            Guid.NewGuid(), businessId, requestId, branchId, inventoryLotId,
            productId, variantId, actorUserId, quantity, reason,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim(), createdAtUtc);
    }
}

using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;

namespace eMarket.Domain.Businesses.Entities;

public sealed class ProducerSupplyOffer
{
    private ProducerSupplyOffer() { }

    private ProducerSupplyOffer(Guid id, BusinessId producerBusinessId, ProductId productId, Guid? variantId,
        int availableUnits, decimal unitPrice, string currency, int leadTimeDays,
        int? minimumOrderQuantity, int? orderMultipleUnits, DateTime createdAtUtc)
    {
        Id = id;
        ProducerBusinessId = producerBusinessId;
        ProductId = productId;
        VariantId = variantId;
        AvailableUnits = availableUnits;
        UnitPrice = unitPrice;
        Currency = currency;
        LeadTimeDays = leadTimeDays;
        MinimumOrderQuantity = minimumOrderQuantity;
        OrderMultipleUnits = orderMultipleUnits;
        IsLocal = false;
        IsVerified = false;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public BusinessId ProducerBusinessId { get; private set; } = default!;
    public ProductId ProductId { get; private set; } = default!;
    public Guid? VariantId { get; private set; }
    public int AvailableUnits { get; private set; }
    public decimal UnitPrice { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public int LeadTimeDays { get; private set; }
    public int? MinimumOrderQuantity { get; private set; }
    public int? OrderMultipleUnits { get; private set; }
    public bool IsLocal { get; private set; }
    public bool IsVerified { get; private set; }
    public DateTime? VerifiedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static ProducerSupplyOffer Create(BusinessId producerBusinessId, ProductId productId,
        int availableUnits, decimal unitPrice, string currency, int leadTimeDays, DateTime nowUtc,
        int? minimumOrderQuantity = null, int? orderMultipleUnits = null, Guid? variantId = null)
    {
        ArgumentNullException.ThrowIfNull(producerBusinessId);
        ArgumentNullException.ThrowIfNull(productId);
        if (variantId == Guid.Empty) throw new ArgumentException("Variant ID cannot be empty.", nameof(variantId));
        if (availableUnits <= 0) throw new ArgumentOutOfRangeException(nameof(availableUnits));
        if (unitPrice <= 0) throw new ArgumentOutOfRangeException(nameof(unitPrice));
        if (string.IsNullOrWhiteSpace(currency) || currency.Length > 10)
            throw new ArgumentException("A valid currency code is required.", nameof(currency));
        if (leadTimeDays < 0 || leadTimeDays > 365)
            throw new ArgumentOutOfRangeException(nameof(leadTimeDays));
        if (minimumOrderQuantity is <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumOrderQuantity));
        if (orderMultipleUnits is <= 0)
            throw new ArgumentOutOfRangeException(nameof(orderMultipleUnits));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));
        return new ProducerSupplyOffer(Guid.NewGuid(), producerBusinessId, productId,
            variantId, availableUnits, unitPrice, currency.Trim().ToUpperInvariant(), leadTimeDays,
            minimumOrderQuantity, orderMultipleUnits, nowUtc);
    }

    public void Verify(bool isLocal, DateTime verifiedAtUtc)
    {
        if (verifiedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Verification timestamp must be UTC.", nameof(verifiedAtUtc));
        IsVerified = true;
        IsLocal = isLocal;
        VerifiedAtUtc = verifiedAtUtc;
        UpdatedAtUtc = verifiedAtUtc;
    }

    public void FulfillUnits(int quantity, DateTime updatedAtUtc)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (updatedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(updatedAtUtc));
        if (quantity > AvailableUnits)
            throw new InvalidOperationException("Fulfilled quantity exceeds the supplier's remaining offer capacity.");
        AvailableUnits -= quantity;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void UpdateAvailability(int availableUnits, DateTime updatedAtUtc)
    {
        if (availableUnits < 0) throw new ArgumentOutOfRangeException(nameof(availableUnits));
        if (updatedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.", nameof(updatedAtUtc));
        AvailableUnits = availableUnits;
        UpdatedAtUtc = updatedAtUtc;
    }
}

using eMarket.Domain.Procurement;

namespace eMarket.Domain.Payments;

// Identity is determined by the reference tuple, never by the provider basket ID.
public sealed class PaymentAllocation
{
    private PaymentAllocation() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public PaymentId PaymentId { get; private set; }
    public Guid? OrderId { get; private set; }
    public Guid? OrderItemId { get; private set; }
    public Guid? PurchaseOrderId { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid ProviderBasketItemId { get; private set; }
    public decimal GrossAmount { get; private set; }
    public decimal OriginalCommissionRate { get; private set; }
    public decimal CommissionAmount { get; private set; }
    public decimal SellerAmount { get; private set; }
    public string Currency { get; private set; } = null!;

    internal static PaymentAllocation FromSnapshot(PaymentId paymentId, CommissionSnapshotLine line) => new()
    {
        PaymentId = paymentId, OrderId = line.OrderId, OrderItemId = line.OrderItemId,
        BusinessId = line.BusinessId, ProviderBasketItemId = line.ProviderBasketItemId,
        GrossAmount = line.GrossAmount, OriginalCommissionRate = line.OriginalCommissionRate,
        CommissionAmount = line.CommissionAmount, SellerAmount = line.SellerAmount,
        Currency = line.Currency.ToString()
    };

    internal static PaymentAllocation FromPurchase(PaymentId paymentId, SupplierPurchaseOrder order) => new()
    {
        PaymentId = paymentId, PurchaseOrderId = order.Id, ProviderBasketItemId = order.ProductId.Value,
        BusinessId = order.SupplierBusinessId.Value, GrossAmount = order.ReceivedAmount,
        OriginalCommissionRate = order.CommissionRateSnapshot, CommissionAmount = order.PlatformCommissionAmount,
        SellerAmount = order.SupplierPayableAmount, Currency = order.Currency
    };

    public bool Matches(PaymentId paymentId, CommissionSnapshotLine line) =>
        PaymentId == paymentId && PurchaseOrderId is null && OrderId == line.OrderId &&
        OrderItemId == line.OrderItemId && BusinessId == line.BusinessId &&
        ProviderBasketItemId == line.ProviderBasketItemId && GrossAmount == line.GrossAmount &&
        OriginalCommissionRate == line.OriginalCommissionRate && CommissionAmount == line.CommissionAmount &&
        SellerAmount == line.SellerAmount && Currency == line.Currency.ToString();

    public bool Matches(PaymentId paymentId, SupplierPurchaseOrder order) =>
        PaymentId == paymentId && PurchaseOrderId == order.Id && OrderId is null && OrderItemId is null &&
        ProviderBasketItemId == order.ProductId.Value && BusinessId == order.SupplierBusinessId.Value &&
        GrossAmount == order.ReceivedAmount && OriginalCommissionRate == order.CommissionRateSnapshot &&
        CommissionAmount == order.PlatformCommissionAmount && SellerAmount == order.SupplierPayableAmount &&
        Currency == order.Currency;
}

using eMarket.Domain.Businesses;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Common.Interfaces.Payments;

// Bind the gateway item to the validated receipt before handing it to the provider adapter.
public sealed class PurchaseOrderCheckout
{
    private readonly Guid paymentId;
    private readonly Guid purchaseOrderId;
    private readonly decimal gross;
    private readonly decimal commission;
    private readonly string currency;
    private readonly PaymentGatewayMerchant merchant;
    private readonly PaymentGatewayItem item;

    private PurchaseOrderCheckout(Payment payment, SupplierPurchaseOrder order, string key, string productName)
    {
        paymentId = payment.Id.Value;
        purchaseOrderId = order.Id;
        gross = payment.Amount.Amount;
        commission = payment.PlatformCommissionAmount.Amount;
        currency = payment.Amount.Currency.ToString();
        merchant = new PaymentGatewayMerchant(key, payment.PlatformCommissionRate);
        item = new PaymentGatewayItem(order.ProductId.Value, productName, order.UnitPriceSnapshot,
            order.ReceivedUnits, OriginalSellerAmount: payment.SellerAmount.Amount);
    }

    public static Result<PaymentGatewayRequest> CreateRequest(Payment payment, SupplierPurchaseOrder order,
        Guid purchaseOrderId, BusinessId supplierId, string subMerchantKey, string productName,
        string callbackUrl, PaymentBuyer buyer, PaymentGatewayAddress address)
    {
        if (payment is null || order is null || payment.Status != PaymentStatus.Pending ||
            order.Status != SupplierPurchaseOrderStatus.Received || order.PaymentConfirmedAtUtc.HasValue ||
            order.Id != purchaseOrderId || order.SupplierBusinessId != supplierId ||
            string.IsNullOrWhiteSpace(subMerchantKey) || string.IsNullOrWhiteSpace(productName) ||
            !payment.MatchesPurchaseOrder(order))
            return Result<PaymentGatewayRequest>.Failure(new Error("Payment.InvalidPurchaseOrderAllocation",
                "The payment does not match the supplier purchase order."));

        var checkout = new PurchaseOrderCheckout(payment, order, subMerchantKey, productName);
        return Result<PaymentGatewayRequest>.Success(new PaymentGatewayRequest(
            checkout.paymentId, null, null, PaymentGatewayPaymentType.B2BPurchaseOrder,
            checkout.gross, checkout.currency, callbackUrl, buyer, checkout.merchant, address,
            Array.AsReadOnly(new[] { checkout.item }), purchaseOrderId) { PurchaseOrderCheckout = checkout });
    }

    public bool Matches(PaymentGatewayRequest request) =>
        request.PaymentType == PaymentGatewayPaymentType.B2BPurchaseOrder &&
        request.PaymentId == paymentId && request.PurchaseOrderId == purchaseOrderId &&
        request.OrderId is null && request.SubscriptionId is null && request.CheckoutId is null &&
        request.Amount == gross && request.Currency == currency && request.Merchant == merchant &&
        request.Items is { Count: 1 } && request.Items.Single() == item &&
        item.OriginalSellerAmount + commission == gross;
}

using eMarket.Domain.Common;

namespace eMarket.Domain.Payments;

// Internal order-item identity is distinct from the existing provider basket ID.
public sealed record CommissionSnapshotLine(
    Guid OrderId, Guid BusinessId, Guid? OrderItemId, Guid ProviderBasketItemId,
    decimal GrossAmount, decimal OriginalCommissionRate, decimal CommissionAmount,
    decimal SellerAmount, Currency Currency)
{
    public static CommissionSnapshotLine Create(Guid orderId, Guid businessId,
        Guid? orderItemId, Guid basketItemId, decimal gross, decimal rate, Currency currency)
    {
        if (orderId == Guid.Empty || businessId == Guid.Empty || basketItemId == Guid.Empty ||
            orderItemId == Guid.Empty || gross < 0 || rate < 0 || rate > 100 ||
            decimal.Round(gross, 2, MidpointRounding.AwayFromZero) != gross ||
            decimal.Round(rate, 2, MidpointRounding.AwayFromZero) != rate)
            throw new ArgumentException("Invalid commission snapshot input.");

        var seller = decimal.Round(gross * (1m - rate / 100m), 2, MidpointRounding.AwayFromZero);
        return new(orderId, businessId, orderItemId, basketItemId, gross, rate,
            gross - seller, seller, currency);
    }
}

using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Sales.Payments.Commands.CreatePayment;

internal sealed record SnapshotBasketLine(Guid OrderId, Guid BusinessId, Guid? OrderItemId,
    Guid ProviderBasketItemId, string Name, decimal UnitPrice, int Quantity,
    Currency Currency, string SubMerchantKey);

internal static class SnapshotBasketAllocation
{
    internal static Result<IReadOnlyList<PaymentGatewayItem>> Create(Payment payment,
        IReadOnlyCollection<SnapshotBasketLine> basket)
    {
        var error = new Error("Payment.InvalidCommissionSnapshot", "Provider basket does not match original commission allocation; reconciliation required.");
        if (payment is null || basket is null)
            return Result<IReadOnlyList<PaymentGatewayItem>>.Failure(error);
        var snapshot = payment.GetCommissionSnapshot();
        if (snapshot.IsFailure)
            return Result<IReadOnlyList<PaymentGatewayItem>>.Failure(snapshot.Error);

        var remaining = snapshot.Value!.ToDictionary(x => (x.OrderId, x.OrderItemId));
        var items = new List<PaymentGatewayItem>();
        try
        {
            foreach (var item in basket)
            {
                if (item is null || !remaining.Remove((item.OrderId, item.OrderItemId), out var line) ||
                    line.BusinessId != item.BusinessId || line.ProviderBasketItemId != item.ProviderBasketItemId ||
                    line.Currency != item.Currency || item.Quantity <= 0 || item.UnitPrice < 0 ||
                    line.GrossAmount != item.UnitPrice * item.Quantity || string.IsNullOrWhiteSpace(item.SubMerchantKey))
                    return Result<IReadOnlyList<PaymentGatewayItem>>.Failure(error);
                items.Add(new(item.ProviderBasketItemId, item.Name, item.UnitPrice, item.Quantity,
                    new PaymentGatewayMerchant(item.SubMerchantKey, line.OriginalCommissionRate), line.SellerAmount));
            }
            if (remaining.Count != 0)
                return Result<IReadOnlyList<PaymentGatewayItem>>.Failure(error);
            return Result<IReadOnlyList<PaymentGatewayItem>>.Success(items.AsReadOnly());
        }
        catch (OverflowException)
        {
            return Result<IReadOnlyList<PaymentGatewayItem>>.Failure(error);
        }
    }
}

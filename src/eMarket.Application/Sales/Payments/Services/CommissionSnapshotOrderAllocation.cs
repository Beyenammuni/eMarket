using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Sales.Payments.Services;

internal sealed record OrderCommissionAllocation(Order Order, decimal Commission);

internal static class CommissionSnapshotOrderAllocation
{
    internal static Result<IReadOnlyList<OrderCommissionAllocation>> Create(
        Payment payment,
        IReadOnlyCollection<Order> orders)
    {
        var error = new Error(
            "Payment.InvalidCommissionSnapshot",
            "Original commission snapshot does not match checkout orders; reconciliation required.");

        if (payment is null || orders is null || orders.Count == 0 ||
            orders.Any(x => x is null) ||
            orders.Select(x => x.Id.Value).Distinct().Count() != orders.Count)
            return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

        var snapshotResult = payment.GetCommissionSnapshot();
        if (snapshotResult.IsFailure)
            return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(snapshotResult.Error);

        var snapshot = snapshotResult.Value!;
        var orderIds = orders.Select(x => x.Id.Value).ToHashSet();

        if (snapshot.Any(x => !orderIds.Contains(x.OrderId)) ||
            snapshot.Select(x => x.OrderId).Distinct().Count() != orders.Count)
            return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

        try
        {
            var allocations = new List<OrderCommissionAllocation>();

            foreach (var order in orders)
            {
                var lines = snapshot.Where(x => x.OrderId == order.Id.Value).ToArray();

                if (lines.Length == 0 ||
                    lines.Any(x => x.BusinessId != order.BusinessId.Value ||
                                   x.Currency != payment.Amount.Currency))
                    return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

                var productLines = lines.Where(x => x.OrderItemId.HasValue).ToArray();

                if (productLines.Length != order.Items.Count)
                    return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

                foreach (var item in order.Items)
                {
                    var matches = productLines.Where(x => x.OrderItemId == item.Id).ToArray();

                    if (matches.Length != 1 ||
                        matches[0].ProviderBasketItemId != item.ProductId.Value ||
                        matches[0].GrossAmount != item.UnitPrice.Amount * item.Quantity ||
                        item.UnitPrice.Currency != payment.Amount.Currency)
                        return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);
                }

                var deliveryLines = lines.Where(x => !x.OrderItemId.HasValue).ToArray();

                if (order.ShippingFee > 0m)
                {
                    if (deliveryLines.Length != 1 ||
                        deliveryLines[0].ProviderBasketItemId != order.Id.Value ||
                        deliveryLines[0].GrossAmount != order.ShippingFee)
                        return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);
                }
                else if (deliveryLines.Length != 0)
                {
                    return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);
                }

                if (lines.Sum(x => x.GrossAmount) != order.TotalAmount)
                    return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

                allocations.Add(new OrderCommissionAllocation(
                    order,
                    lines.Sum(x => x.CommissionAmount)));
            }

            if (orders.Sum(x => x.TotalAmount) != payment.Amount.Amount ||
                allocations.Sum(x => x.Commission) != payment.PlatformCommissionAmount.Amount)
                return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);

            return Result<IReadOnlyList<OrderCommissionAllocation>>.Success(
                allocations.AsReadOnly());
        }
        catch (OverflowException)
        {
            return Result<IReadOnlyList<OrderCommissionAllocation>>.Failure(error);
        }
    }
}

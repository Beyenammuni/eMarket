using eMarket.Domain.Common;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Common.Interfaces.Payments;

public static class OrderBasketValidation
{
    public static Result Validate(PaymentGatewayRequest request)
    {
        var error = new Error("Payment.InvalidOrderBasket", "Invalid original order basket allocation; provider not dispatched.");
        if (request.PaymentType != PaymentGatewayPaymentType.Order)
            return Result.Success();
        if (request.Items is null || request.Items.Count == 0 || request.Amount <= 0 ||
            !IsMoney(request.Amount) || !Enum.GetNames<Currency>().Contains(request.Currency))
            return Result.Failure(error);
        try
        {
            decimal total = 0;
            foreach (var item in request.Items)
            {
                if (item is null || item.ProductId == Guid.Empty || item.Quantity <= 0 || item.Price < 0 ||
                    item.Merchant is null || string.IsNullOrWhiteSpace(item.Merchant.SubMerchantKey) ||
                    item.Merchant.PlatformCommissionRate < 0 || item.Merchant.PlatformCommissionRate > 100 ||
                    item.OriginalSellerAmount is not decimal seller)
                    return Result.Failure(error);
                var gross = item.Price * item.Quantity;
                if (!IsMoney(gross) || !IsMoney(seller) || seller < 0 || seller > gross)
                    return Result.Failure(error);
                total += gross;
            }
            return total == request.Amount ? Result.Success() : Result.Failure(error);
        }
        catch (OverflowException)
        {
            return Result.Failure(error);
        }
    }

    private static bool IsMoney(decimal amount) => amount == decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}

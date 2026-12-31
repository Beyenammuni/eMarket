namespace eMarket.Application.AI.Merchant;

public readonly record struct MerchantInventoryStockProjection(
    int AvailableStock,
    int ExcludedUntrackedStockUnits,
    int LotInventoryMismatchUnits)
{
    public static MerchantInventoryStockProjection Calculate(
        int aggregateAvailableStock,
        int eligibleLotAvailableStock)
    {
        var aggregate = Math.Max(0, aggregateAvailableStock);
        var eligibleLots = Math.Max(0, eligibleLotAvailableStock);

        return new MerchantInventoryStockProjection(
            Math.Min(aggregate, eligibleLots),
            Math.Max(0, aggregate - eligibleLots),
            Math.Max(0, eligibleLots - aggregate));
    }
}

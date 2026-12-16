namespace eMarket.Domain.Catalog.Products.Nutrition;

/// <summary>Declared contents of one sellable package. Each is never assumed to be a mass.</summary>
public sealed record ProductPackage
{
    private ProductPackage() { }

    private ProductPackage(decimal netAmount, PackageMeasurementUnit unit, int unitsPerPackage, decimal? edibleFraction)
    {
        NetAmount = netAmount;
        Unit = unit;
        UnitsPerPackage = unitsPerPackage;
        EdibleFraction = edibleFraction;
    }

    public decimal NetAmount { get; private init; }
    public PackageMeasurementUnit Unit { get; private init; }
    public int UnitsPerPackage { get; private init; }
    /// <summary>Fraction of declared mass/volume that is consumable; null means unknown.</summary>
    public decimal? EdibleFraction { get; private init; }

    public static ProductPackage Create(decimal netAmount, PackageMeasurementUnit unit, int unitsPerPackage = 1, decimal? edibleFraction = null)
    {
        if (netAmount <= 0) throw new ArgumentOutOfRangeException(nameof(netAmount));
        if (!Enum.IsDefined(unit)) throw new ArgumentOutOfRangeException(nameof(unit));
        if (unitsPerPackage <= 0) throw new ArgumentOutOfRangeException(nameof(unitsPerPackage));
        if (edibleFraction is <= 0 or > 1) throw new ArgumentOutOfRangeException(nameof(edibleFraction));
        return new(netAmount, unit, unitsPerPackage, edibleFraction);
    }
}

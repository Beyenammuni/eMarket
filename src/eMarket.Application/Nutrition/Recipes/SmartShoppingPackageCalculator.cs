using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Nutrition.Recipes;

namespace eMarket.Application.Nutrition.Recipes;

/// <summary>Calculates whole package counts only when recipe and package units are explicitly compatible.</summary>
public static class SmartShoppingPackageCalculator
{
    public static bool IsUnitCompatible(MeasurementUnit recipeUnit, ProductPackage? package) =>
        package is not null && package.Unit == ToPackageUnit(recipeUnit) && recipeUnit != MeasurementUnit.Each;

    public static int? Calculate(decimal requiredQuantity, MeasurementUnit recipeUnit, ProductPackage? package)
    {
        if (requiredQuantity <= 0 || package is null || !IsUnitCompatible(recipeUnit, package)) return null;
        // The current domain does not define whether an "Each" package contains portions or multipacks.
        if (recipeUnit == MeasurementUnit.Each) return null;
        if (package.EdibleFraction is null)
            return null;
        var declaredCapacity =
    package.NetAmount * package.EdibleFraction.Value;
        if (declaredCapacity <= 0) return null;
        var packages = decimal.Ceiling(requiredQuantity / declaredCapacity);
        return packages > int.MaxValue ? null : (int)packages;
    }

    private static PackageMeasurementUnit ToPackageUnit(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Gram => PackageMeasurementUnit.Gram,
        MeasurementUnit.Milliliter => PackageMeasurementUnit.Milliliter,
        _ => PackageMeasurementUnit.Each
    };
}

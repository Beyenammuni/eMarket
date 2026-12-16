using eMarket.Application.Nutrition.Recipes;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Nutrition.Recipes;

namespace eMarket.UnitTests.Nutrition;

public sealed class SmartShoppingPackageCalculatorTests
{
    [Fact]
    public void Calculates_package_count_using_total_package_net_amount()
    {
        var package = ProductPackage.Create(
            250,
            PackageMeasurementUnit.Gram,
            unitsPerPackage: 2);

        Assert.Null(SmartShoppingPackageCalculator.Calculate(
            501, MeasurementUnit.Gram, package));

        Assert.Null(SmartShoppingPackageCalculator.Calculate(
            500, MeasurementUnit.Gram, package));

        Assert.Null(SmartShoppingPackageCalculator.Calculate(
            250, MeasurementUnit.Gram, package));
    }

    [Fact]
    public void Applies_declared_edible_fraction_when_present()
    {
        var package = ProductPackage.Create(500, PackageMeasurementUnit.Gram, edibleFraction: 0.8m);

        Assert.Equal(1, SmartShoppingPackageCalculator.Calculate(400, MeasurementUnit.Gram, package));
        Assert.Equal(2, SmartShoppingPackageCalculator.Calculate(401, MeasurementUnit.Gram, package));
    }

    [Fact]
    public void Refuses_unit_conversion_or_ambiguous_each_package()
    {
        var grams = ProductPackage.Create(500, PackageMeasurementUnit.Gram);
        var each = ProductPackage.Create(1, PackageMeasurementUnit.Each);

        Assert.Null(SmartShoppingPackageCalculator.Calculate(1, MeasurementUnit.Gram, null));
        Assert.Null(SmartShoppingPackageCalculator.Calculate(1, MeasurementUnit.Milliliter, grams));
        Assert.Null(SmartShoppingPackageCalculator.Calculate(1, MeasurementUnit.Each, each));
    }

    [Fact]
    public void Refuses_invalid_or_overflowing_requirements()
    {
        var package = ProductPackage.Create(1, PackageMeasurementUnit.Gram);

        Assert.Null(SmartShoppingPackageCalculator.Calculate(0, MeasurementUnit.Gram, package));
        Assert.Null(SmartShoppingPackageCalculator.Calculate(decimal.MaxValue, MeasurementUnit.Gram, package));
    }
}

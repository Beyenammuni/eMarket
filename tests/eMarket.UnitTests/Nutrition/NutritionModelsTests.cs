using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Common;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.Application.Nutrition.Basket;
using eMarket.Application.Mapping;
using eMarket.Application.Nutrition.Services;

namespace eMarket.UnitTests.Nutrition;

public sealed class NutritionModelsTests
{
    [Fact]
    public void Package_preserves_net_quantity_unit_and_edible_fraction()
    {
        var package = ProductPackage.Create(500, PackageMeasurementUnit.Gram, 2, 0.8m);
        Assert.Equal(500, package.NetAmount);
        Assert.Equal(PackageMeasurementUnit.Gram, package.Unit);
        Assert.Equal(2, package.UnitsPerPackage);
        Assert.Equal(0.8m, package.EdibleFraction);
    }

    [Fact]
    public void Package_rejects_zero_quantity_and_invalid_consumable_fraction()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductPackage.Create(0, PackageMeasurementUnit.Gram));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductPackage.Create(10, PackageMeasurementUnit.Gram, edibleFraction: 1.1m));
    }

    [Fact]
    public void Recipe_records_explicit_ingredient_quantity_and_unit()
    {
        var recipe = Recipe.Create(Guid.NewGuid(), "Example recipe", 2);
        recipe.AddIngredient("Flour", 125, MeasurementUnit.Gram);
        var ingredient = Assert.Single(recipe.Ingredients);
        Assert.Equal(125, ingredient.Quantity);
        Assert.Equal(MeasurementUnit.Gram, ingredient.Unit);
        Assert.Null(ingredient.ProductId);
    }

    [Fact]
    public void Weekly_plan_rejects_entries_outside_week()
    {
        var plan = WeeklyMealPlan.Create(Guid.NewGuid(), new DateOnly(2026, 12, 7));
        Assert.Throws<ArgumentException>(() => plan.AddEntry(Guid.NewGuid(), new DateOnly(2026, 12, 14), "Dinner", 2));
    }

    [Fact]
    public void Basket_calculates_all_nutrients_from_verified_package_mass_and_cart_package_count()
    {
        var product = CreateVerifiedProduct();
        product.SetPackage(ProductPackage.Create(250, PackageMeasurementUnit.Gram, 1, edibleFraction: 1m));

        var result = new NutritionBasketCalculator().Calculate([new NutritionBasketLine(product, 2)]);

        Assert.Equal(500m, result.Totals.EnergyKcal);
        Assert.Equal(25m, result.Totals.ProteinGrams);
        Assert.Equal(50m, result.Totals.CarbohydratesGrams);
        Assert.Equal(10m, result.Totals.SugarsGrams);
        Assert.Equal(15m, result.Totals.FatGrams);
        Assert.Equal(5m, result.Totals.SaturatedFatGrams);
        Assert.Equal(10m, result.Totals.FiberGrams);
        Assert.Equal(2.5m, result.Totals.SaltGrams);
        Assert.Equal(1, result.CalculatedItemCount);
        Assert.Empty(result.UncalculatedItems);
    }

    [Fact]
    public void Basket_applies_edible_fraction_to_package_quantity()
    {
        var product = CreateVerifiedProduct();
        product.SetPackage(ProductPackage.Create(250, PackageMeasurementUnit.Gram, 1, edibleFraction: 0.8m));

        var result = new NutritionBasketCalculator().Calculate([new NutritionBasketLine(product, 2)]);

        Assert.Equal(400m, result.Totals.EnergyKcal);
        Assert.Equal(20m, result.Totals.ProteinGrams);
        Assert.Equal(1, result.CalculatedItemCount);
    }

    [Fact]
    public void Basket_skips_unverified_products_and_reports_reason()
    {
        var product = CreateVerifiedProduct();
        product.SetPackage(ProductPackage.Create(250, PackageMeasurementUnit.Gram, edibleFraction: 1m));
        product.NutritionProfile!.Update(NutritionMeasurementBasis.Per100Grams, NutritionProductCategory.GeneralFood, 100, 5, 10, 2, null, 3, 1, null, 2, 0.5m, null, null, null, null, null, "Test", null, null);

        var result = new NutritionBasketCalculator().Calculate([new NutritionBasketLine(product, 3)]);

        Assert.Equal(0, result.CalculatedItemCount);
        Assert.Equal(0m, result.Totals.EnergyKcal);
        Assert.Contains("verified", Assert.Single(result.UncalculatedItems).Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Basket_skips_products_with_incompatible_package_measurement_basis()
    {
        var product = CreateVerifiedProduct();
        product.SetPackage(ProductPackage.Create(500, PackageMeasurementUnit.Milliliter, edibleFraction: 1m));

        var result = new NutritionBasketCalculator().Calculate([new NutritionBasketLine(product, 1)]);

        Assert.Equal(0, result.CalculatedItemCount);
        Assert.Equal(0m, result.Totals.EnergyKcal);
        Assert.Contains("per 100 g", Assert.Single(result.UncalculatedItems).Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NutriScore_uses_solid_food_sugar_threshold_and_official_2023_grade_boundaries()
    {
        var atBoundary = CreateNutriProfile(NutritionProductCategory.GeneralFood, NutritionMeasurementBasis.Per100Grams, sugar: 3.4m);
        var aboveBoundary = CreateNutriProfile(NutritionProductCategory.GeneralFood, NutritionMeasurementBasis.Per100Grams, sugar: 3.4001m);
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        var a = calculator.Calculate(atBoundary);
        var b = calculator.Calculate(aboveBoundary);
        Assert.True(a.IsEvaluable); Assert.Equal(0m, a.Score); Assert.Equal("A", a.NutriScoreGrade);
        Assert.Equal(1m, b.Score); Assert.Equal("B", b.NutriScoreGrade);
    }

    [Fact]
    public void NutriScore_returns_no_score_when_required_nutrients_are_missing_or_basis_is_wrong()
    {
        var incomplete = CreateNutriProfile(NutritionProductCategory.GeneralFood, NutritionMeasurementBasis.Per100Grams, sugar: null);
        var wrongBasis = CreateNutriProfile(NutritionProductCategory.GeneralFood, NutritionMeasurementBasis.Per100Milliliters, sugar: 0);
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        Assert.False(calculator.Calculate(incomplete).IsEvaluable);
        Assert.Null(calculator.Calculate(incomplete).Score);
        Assert.False(calculator.Calculate(wrongBasis).IsEvaluable);
    }

    [Fact]
    public void NutriScore_uses_cheese_exception_and_fats_category_grade_thresholds()
    {
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        var cheese = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.Cheese, NutritionMeasurementBasis.Per100Grams, 0));
        var oil = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.FatsAndOils, NutritionMeasurementBasis.Per100Grams, 0, fat: 100, saturates: 0, fiber: 20, protein: 20, fvl: 100));

        Assert.True(cheese.IsEvaluable);
        Assert.Equal("2023", cheese.AlgorithmVersion);
        Assert.Equal("A", cheese.NutriScoreGrade);
        Assert.True(oil.IsEvaluable);
        Assert.Equal("A", oil.NutriScoreGrade);
    }

    [Fact]
    public void NutriScore_red_meat_caps_protein_points_at_two()
    {
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        var general = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.GeneralFood, NutritionMeasurementBasis.Per100Grams, 0, protein: 17));
        var redMeat = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.RedMeat, NutritionMeasurementBasis.Per100Grams, 0, protein: 17));
        Assert.Equal(-6m, general.Score);
        Assert.Equal(-2m, redMeat.Score);
    }

    [Fact]
    public void NutriScore_fats_saturates_ratio_uses_official_strict_boundaries()
    {
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        var atTenPercent = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.FatsAndOils, NutritionMeasurementBasis.Per100Grams, 0, fat: 100, saturates: 10));
        var aboveTenPercent = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.FatsAndOils, NutritionMeasurementBasis.Per100Grams, 0, fat: 100, saturates: 10.001m));
        Assert.Equal(4m, atTenPercent.Score);
        Assert.Equal(4m, aboveTenPercent.Score);
    }

    [Fact]
    public void NutriScore_fats_category_requires_total_fat_for_saturates_ratio()
    {
        var profile = CreateNutriProfile(NutritionProductCategory.NutsAndSeeds, NutritionMeasurementBasis.Per100Grams, 0, fat: null);
        var result = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator().Calculate(profile);
        Assert.False(result.IsEvaluable);
        Assert.Null(result.Score);
        Assert.Contains("total fat", result.MissingData);
    }

    [Fact]
    public void NutriScore_never_infers_water_from_beverage_category()
    {
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        var unknown = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.Beverage, NutritionMeasurementBasis.Per100Milliliters, 0));
        var water = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.Beverage, NutritionMeasurementBasis.Per100Milliliters, 0, isWater: true));
        var otherDrink = calculator.Calculate(CreateNutriProfile(NutritionProductCategory.Beverage, NutritionMeasurementBasis.Per100Milliliters, 0, isWater: false));

        Assert.False(unknown.IsEvaluable);
        Assert.Contains("trusted water/non-water classification", unknown.MissingData);
        Assert.Equal("A", water.NutriScoreGrade);
        Assert.Equal("B", otherDrink.NutriScoreGrade);
    }

    [Fact]
    public void Nutrition_import_requires_explicit_water_tag_and_verified_profile_before_water_grade()
    {
        var waterData = new NutritionDataResult
        {
            ProductName = "Water", MeasurementBasis = NutritionMeasurementBasis.Per100Milliliters,
            CategoriesTags = ["en:beverages", "en:waters"], SourceName = "Open Food Facts",
            RetrievedAtUtc = DateTime.UtcNow, EnergyKcal = 0
        };
        var profile = NutritionDataMapper.Map(ProductId.New(), waterData)!;
        var calculator = new eMarket.Application.Nutrition.Scoring.NutritionScoreCalculator();
        Assert.True(profile.IsWater);
        Assert.False(calculator.Calculate(profile).IsEvaluable);
        profile.Verify(Guid.NewGuid());
        Assert.Equal("A", calculator.Calculate(profile).NutriScoreGrade);

        var genericDrink = NutritionDataMapper.Map(ProductId.New(), waterData with { CategoriesTags = ["en:beverages"] })!;
        Assert.False(genericDrink.IsWater);
        Assert.False(calculator.Calculate(genericDrink).IsEvaluable);
    }

    private static Product CreateVerifiedProduct()
    {
        var created = Product.Create(BusinessId.New(), CategoryId.New(), ProductName.Create("Food"), ProductDescription.Create("food"), Money.Create(1m, Currency.USD), Sku.Create(Guid.NewGuid().ToString("N")));
        var p = created.Value;
        var profile = ProductNutritionProfile.Create(p.Id, NutritionMeasurementBasis.Per100Grams, NutritionProductCategory.GeneralFood, 100, 5, 10, 2, null, 3, 1, null, 2, 0.5m, null, null, null, null, null, "test", null, null);
        profile.Verify(Guid.NewGuid()); p.SetNutritionProfile(profile);
        return p;
    }

    private static ProductNutritionProfile CreateNutriProfile(NutritionProductCategory category, NutritionMeasurementBasis basis, decimal? sugar, decimal? fat = 0, decimal? saturates = 0, decimal? fiber = 0, decimal? protein = 0, decimal? fvl = 0, bool? isWater = null)
    {
        var p = ProductNutritionProfile.Create(ProductId.New(), basis, category, 0, protein, 0, sugar, null, fat, saturates, null, fiber, 0, null, null, null, null, null, "test", fvl, false, isWater);
        p.Verify(Guid.NewGuid()); return p;
    }
}

using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Recommendations;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Health;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Nutrition;

public sealed class NutritionRecommendationEngineTests
{
    private readonly NutritionRecommendationEngine _engine = new(
        new AllergenSafetyEvaluator(),
        new DietaryCompatibilityEvaluator());

    [Fact]
    public void Recommend_Should_ExcludeProductWithAllergenConflict()
    {
        var profile = CreateHealthProfile();
        profile.AddAllergy(AllergenType.Milk);
        var product = CreateProduct();
        product.AddAllergen(ProductAllergen.Create(
            product.Id,
            AllergenType.Milk,
            AllergenPresence.Contains));
        product.UpdateAllergenInformationStatus(
            AllergenInformationStatus.Complete);
        AddVerifiedNutrition(product);

        var recommendations = _engine.Recommend([product], profile);

        recommendations.Should().BeEmpty();
    }

    [Fact]
    public void Recommend_Should_ExcludeProductWithUnknownAllergenInformation()
    {
        var profile = CreateHealthProfile();
        var product = CreateProduct();
        AddVerifiedNutrition(product);

        var recommendations = _engine.Recommend([product], profile);

        recommendations.Should().BeEmpty();
    }

    [Fact]
    public void Recommend_Should_IncludeVerifiedInStockProductWithCompleteAllergenStatus()
    {
        var profile = CreateHealthProfile();
        var product = CreateProduct();
        product.UpdateAllergenInformationStatus(
            AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(product);

        var recommendations = _engine.Recommend([product], profile);

        recommendations.Should().ContainSingle();
        recommendations.Single().HasDataForAllGoals.Should().BeFalse();
        recommendations.Single().DataSource.Should().Be("Manufacturer");
    }

    private static CustomerHealthProfile CreateHealthProfile()
    {
        var profile = CustomerHealthProfile.Create(UserId.New());
        profile.GrantConsent("test-v1");
        return profile;
    }

    private static Product CreateProduct()
    {
        var product = Product.Create(
            BusinessId.New(),
            CategoryId.New(),
            ProductName.Create("Test food"),
            ProductDescription.Create("Test food description"),
            Money.Create(2m, Currency.USD),
            Sku.Create(Guid.NewGuid().ToString("N")),
            null).Value!;

        product.Activate();
        product.IncreaseStock(5);
        return product;
    }

    private static void AddVerifiedNutrition(Product product)
    {
        var nutrition = ProductNutritionProfile.Create(
            product.Id,
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.GeneralFood,
            100m, 5m, 10m, 2m, null, 2m, 1m, null, 3m, 0.1m,
            null, null, null, null, "Ingredients", "Manufacturer",
            null, null);

        nutrition.Verify(Guid.NewGuid());
        product.SetNutritionProfile(nutrition);
    }
}

using eMarket.Application.Mapping;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Nutrition;

public sealed class AllergenDataMapperTests
{
    [Fact]
    public void Map_Should_PreserveSourceAndPreferDeclaredAllergenOverTrace()
    {
        var productId = ProductId.Create(Guid.NewGuid());
        var data = new NutritionDataResult
        {
            ProductName = "Milk chocolate",
            MeasurementBasis = NutritionMeasurementBasis.Per100Grams,
            SourceName = "Open Food Facts",
            AllergenTags = ["en:milk"],
            TracesTags = ["en:milk", "en:peanuts"]
        };

        var allergens = AllergenDataMapper.Map(productId, data);

        allergens.Should().HaveCount(2);
        allergens.Should().ContainSingle(x =>
            x.Allergen == AllergenType.Milk &&
            x.Presence == AllergenPresence.Contains &&
            x.SourceTag == "en:milk" &&
            x.Source == "Open Food Facts");
        allergens.Should().ContainSingle(x =>
            x.Allergen == AllergenType.Peanuts &&
            x.Presence == AllergenPresence.MayContain);
    }

    [Fact]
    public void Map_Should_IgnoreUnrecognizedTagsWithoutClaimingCompleteness()
    {
        var productId = ProductId.Create(Guid.NewGuid());
        var data = new NutritionDataResult
        {
            ProductName = "Product",
            MeasurementBasis = NutritionMeasurementBasis.Per100Grams,
            SourceName = "Open Food Facts",
            AllergenTags = ["en:unknown-ingredient"]
        };

        AllergenDataMapper.Map(productId, data).Should().BeEmpty();
    }
}

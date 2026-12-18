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
        recommendations.Single().GoalScore.Should().BeNull();
    }

    [Fact]
    public void Recommend_Should_RankHigherProteinWithinSameMeasurementBasis()
    {
        var profile = CreateHealthProfile();
        profile.SetNutritionGoals([NutritionGoal.IncreaseProtein]);

        var lowerProtein = CreateProduct("Lower protein");
        lowerProtein.UpdateAllergenInformationStatus(AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(lowerProtein, protein: 4m);

        var higherProtein = CreateProduct("Higher protein");
        higherProtein.UpdateAllergenInformationStatus(AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(higherProtein, protein: 18m);

        var recommendations = _engine.Recommend([lowerProtein, higherProtein], profile).ToArray();

        recommendations[0].ProductId.Should().Be(higherProtein.Id.Value);
        recommendations[0].GoalScore.Should().Be(100m);
        recommendations[1].GoalScore.Should().Be(0m);
        recommendations[0].GoalAssessments.Should().ContainSingle()
            .Which.RelativePercentile.Should().Be(100m);
    }

    [Fact]
    public void Recommend_Should_RankLowerAddedSugarWhenThatGoalIsSelected()
    {
        var profile = CreateHealthProfile();
        profile.SetNutritionGoals([NutritionGoal.ReduceAddedSugar]);

        var higherSugar = CreateProduct("Higher sugar");
        higherSugar.UpdateAllergenInformationStatus(AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(higherSugar, addedSugars: 12m);

        var lowerSugar = CreateProduct("Lower sugar");
        lowerSugar.UpdateAllergenInformationStatus(AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(lowerSugar, addedSugars: 1m);

        var recommendations = _engine.Recommend([higherSugar, lowerSugar], profile).ToArray();

        recommendations[0].ProductId.Should().Be(lowerSugar.Id.Value);
        recommendations[0].GoalScore.Should().Be(100m);
        recommendations[1].GoalScore.Should().Be(0m);
    }

    [Fact]
    public void Recommend_Should_NotInventQuantitativeScoreForGoalsWithoutExplicitTargets()
    {
        var profile = CreateHealthProfile();
        profile.SetNutritionGoals([NutritionGoal.ManageCalorieIntake, NutritionGoal.BalancedNutrition]);

        var product = CreateProduct();
        product.UpdateAllergenInformationStatus(AllergenInformationStatus.NoKnownAllergens);
        AddVerifiedNutrition(product);

        var recommendation = _engine.Recommend([product], profile).Should().ContainSingle().Subject;

        recommendation.GoalScore.Should().BeNull();
        recommendation.Reasons.Should().Contain(reason =>
            reason.Contains("No quantitative score was assigned", StringComparison.Ordinal));
    }

    private static CustomerHealthProfile CreateHealthProfile()
    {
        var profile = CustomerHealthProfile.Create(UserId.New());
        profile.GrantConsent("test-v1");
        return profile;
    }

    private static Product CreateProduct(string name = "Test food")
    {
        var product = Product.Create(
            BusinessId.New(),
            CategoryId.New(),
            ProductName.Create(name),
            ProductDescription.Create("Test food description"),
            Money.Create(2m, Currency.USD),
            Sku.Create(Guid.NewGuid().ToString("N")),
            null).Value!;

        product.Activate();
        product.IncreaseStock(5);
        return product;
    }

    private static void AddVerifiedNutrition(
        Product product,
        decimal? protein = 5m,
        decimal? addedSugars = 2m,
        decimal? fiber = 3m,
        decimal? sodiumMg = 100m)
    {
        var nutrition = ProductNutritionProfile.Create(
            product.Id,
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.GeneralFood,
            100m,
            protein,
            10m,
            2m,
            addedSugars,
            2m,
            1m,
            null,
            fiber,
            0.1m,
            sodiumMg,
            null,
            null,
            null,
            "Ingredients",
            "Manufacturer",
            null,
            null);

        nutrition.Verify(Guid.NewGuid());
        product.SetNutritionProfile(nutrition);
    }
}

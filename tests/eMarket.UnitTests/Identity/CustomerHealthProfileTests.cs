
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Health;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Identity;

public sealed class CustomerHealthProfileTests
{
    [Fact]
    public void Create_ShouldInitializeProfileWithoutConsent()
    {
        var userId = UserId.New();

        var profile = CustomerHealthProfile.Create(userId);

        profile.Id.Should().Be(userId);
        profile.HasActiveConsent.Should().BeFalse();
        profile.Allergies.Should().BeEmpty();
        profile.DietaryPreferences.Should().BeEmpty();
        profile.NutritionGoals.Should().BeEmpty();
    }

    [Fact]
    public void GrantConsent_ShouldActivateConsent()
    {
        var profile = CreateProfile();

        profile.GrantConsent("v1");

        profile.HasActiveConsent.Should().BeTrue();
        profile.ConsentVersion.Should().Be("v1");
        profile.ConsentGrantedAt.Should().NotBeNull();
        profile.ConsentRevokedAt.Should().BeNull();
    }

    [Fact]
    public void AddAllergy_WithoutConsent_ShouldThrow()
    {
        var profile = CreateProfile();

        var act = () => profile.AddAllergy(AllergenType.Milk);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AddAllergy_WithConsent_ShouldAddAllergy()
    {
        var profile = CreateConsentedProfile();

        profile.AddAllergy(AllergenType.Milk);

        profile.Allergies.Should()
            .ContainSingle(x => x.Allergen == AllergenType.Milk);
    }

    [Fact]
    public void AddAllergy_DuplicateAllergy_ShouldNotAddDuplicate()
    {
        var profile = CreateConsentedProfile();

        profile.AddAllergy(AllergenType.Milk);
        profile.AddAllergy(AllergenType.Milk);

        profile.Allergies.Should().ContainSingle();
    }

    [Fact]
    public void RemoveAllergy_ShouldRemoveExistingAllergy()
    {
        var profile = CreateConsentedProfile();
        profile.AddAllergy(AllergenType.Milk);

        profile.RemoveAllergy(AllergenType.Milk);

        profile.Allergies.Should().BeEmpty();
    }

    [Fact]
    public void SetDietaryPreferences_ShouldReplaceExistingPreferences()
    {
        var profile = CreateConsentedProfile();

        profile.SetDietaryPreferences(
            [DietaryPreference.Vegetarian]);

        profile.SetDietaryPreferences(
            [DietaryPreference.Vegan, DietaryPreference.GlutenFree]);

        profile.DietaryPreferences.Should().BeEquivalentTo(
            [DietaryPreference.Vegan, DietaryPreference.GlutenFree]);
    }

    [Fact]
    public void SetNutritionGoals_ShouldStoreGoals()
    {
        var profile = CreateConsentedProfile();

        profile.SetNutritionGoals(
        [
            NutritionGoal.IncreaseProtein,
            NutritionGoal.IncreaseFiber
        ]);

        profile.NutritionGoals.Should().BeEquivalentTo(
        [
            NutritionGoal.IncreaseProtein,
            NutritionGoal.IncreaseFiber
        ]);
    }

    [Fact]
    public void RevokeConsent_ShouldClearHealthData()
    {
        var profile = CreateConsentedProfile();

        profile.AddAllergy(AllergenType.Milk);
        profile.SetDietaryPreferences([DietaryPreference.Vegetarian]);
        profile.SetNutritionGoals([NutritionGoal.IncreaseProtein]);

        profile.RevokeConsent();

        profile.HasActiveConsent.Should().BeFalse();
        profile.ConsentRevokedAt.Should().NotBeNull();
        profile.Allergies.Should().BeEmpty();
        profile.DietaryPreferences.Should().BeEmpty();
        profile.NutritionGoals.Should().BeEmpty();
    }

    [Fact]
    public void GrantConsent_AfterRevocation_ShouldReactivateConsent()
    {
        var profile = CreateConsentedProfile();
        profile.RevokeConsent();

        profile.GrantConsent("v2");

        profile.HasActiveConsent.Should().BeTrue();
        profile.ConsentVersion.Should().Be("v2");
        profile.ConsentRevokedAt.Should().BeNull();
    }

    private static CustomerHealthProfile CreateProfile()
        => CustomerHealthProfile.Create(UserId.New());

    private static CustomerHealthProfile CreateConsentedProfile()
    {
        var profile = CreateProfile();
        profile.GrantConsent("v1");
        return profile;
    }
}

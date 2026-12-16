using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Catalog.Nutrition;

public sealed class ProductNutritionProfileTests
{
    [Fact]
    public void Verify_Should_RecordVerifierIdentity()
    {
        var profile = CreateProfile();
        var verifierId = Guid.NewGuid();

        profile.Verify(verifierId);

        profile.IsVerified.Should().BeTrue();
        profile.LastVerifiedAt.Should().NotBeNull();
        profile.VerifiedByUserId.Should().Be(verifierId);
    }

    [Fact]
    public void Verify_Should_RejectEmptyVerifierIdentity()
    {
        var profile = CreateProfile();

        var act = () => profile.Verify(Guid.Empty);

        act.Should().Throw<ArgumentException>()
            .WithParameterName("verifiedByUserId");
    }

    [Fact]
    public void SetImportProvenance_Should_RecordProviderIdentityAndTimes()
    {
        var profile = CreateProfile();
        var retrievedAt = DateTime.UtcNow.AddMinutes(-2);

        profile.SetImportProvenance(
            "0123456789",
            "https://example.test/product/0123456789",
            retrievedAt);

        profile.SourceProductId.Should().Be("0123456789");
        profile.SourceUrl.Should().Be("https://example.test/product/0123456789");
        profile.SourceRetrievedAtUtc.Should().Be(retrievedAt);
        profile.LastImportedAtUtc.Should().NotBeNull();
    }

    [Fact]
    public void Update_Should_ClearPreviousVerificationIdentity()
    {
        var profile = CreateProfile();
        profile.Verify(Guid.NewGuid());
        profile.SetImportProvenance(
            "123",
            "https://example.test/product/123",
            DateTime.UtcNow);

        profile.Update(
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.GeneralFood,
            120m, 3m, 20m, 4m, null, 2m, 1m, null, 2m, 0.2m,
            null, null, null, null, "Ingredients", "Manufacturer",
            null, null);

        profile.IsVerified.Should().BeFalse();
        profile.LastVerifiedAt.Should().BeNull();
        profile.VerifiedByUserId.Should().BeNull();
        profile.SourceProductId.Should().BeNull();
        profile.SourceUrl.Should().BeNull();
        profile.SourceRetrievedAtUtc.Should().BeNull();
        profile.LastImportedAtUtc.Should().BeNull();
    }

    private static ProductNutritionProfile CreateProfile()
        => ProductNutritionProfile.Create(
            ProductId.Create(Guid.NewGuid()),
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.GeneralFood,
            120m, 3m, 20m, 4m, null, 2m, 1m, null, 2m, 0.2m,
            null, null, null, null, "Ingredients", "Manufacturer",
            null, null);
}

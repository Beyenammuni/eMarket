using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;

namespace eMarket.UnitTests.Inventory;

public sealed class ProducerSupplyOfferTests
{
    [Fact]
    public void Create_AlwaysStartsPendingVerification()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            40, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        Assert.Equal(40, offer.AvailableUnits);
        Assert.Equal(12.5m, offer.UnitPrice);
        Assert.Null(offer.MinimumOrderQuantity);
        Assert.Null(offer.OrderMultipleUnits);
        Assert.False(offer.IsVerified);
        Assert.False(offer.IsLocal);
        Assert.Null(offer.VerifiedAtUtc);
    }

    [Fact]
    public void Create_SnapshotsOptionalVariantIdentity()
    {
        var variantId = Guid.NewGuid();
        var offer = ProducerSupplyOffer.Create(
            BusinessId.New(), ProductId.New(), 40, 12.5m, "TRY", 3,
            new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc),
            variantId: variantId);

        var productOffer = ProducerSupplyOffer.Create(
            BusinessId.New(), ProductId.New(), 40, 12.5m, "TRY", 3,
            new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        Assert.Equal(variantId, offer.VariantId);
        Assert.Null(productOffer.VariantId);
    }

    [Fact]
    public void Create_PreservesExplicitMinimumAndOrderMultiple()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            40, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc),
            minimumOrderQuantity: 5, orderMultipleUnits: 4);

        Assert.Equal(5, offer.MinimumOrderQuantity);
        Assert.Equal(4, offer.OrderMultipleUnits);
    }

    [Fact]
    public void Create_RejectsNonPositiveProcurementTerms()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        Assert.Throws<ArgumentOutOfRangeException>(() => ProducerSupplyOffer.Create(
            BusinessId.New(), ProductId.New(), 40, 12.5m, "TRY", 3, now, minimumOrderQuantity: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProducerSupplyOffer.Create(
            BusinessId.New(), ProductId.New(), 40, 12.5m, "TRY", 3, now, orderMultipleUnits: 0));
    }

    [Fact]
    public void Verify_RequiresUtcAndSetsVerifiedLocalStatus()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            40, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        offer.Verify(true, new DateTime(2026, 12, 18, 11, 0, 0, DateTimeKind.Utc));

        Assert.True(offer.IsVerified);
        Assert.True(offer.IsLocal);
        Assert.NotNull(offer.VerifiedAtUtc);
    }

    [Fact]
    public void UpdateAvailability_RejectsNegativeCapacity()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            40, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            offer.UpdateAvailability(-1, new DateTime(2026, 12, 18, 11, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void FulfillUnits_DecreasesRemainingSupplierCapacity()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            40, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        offer.FulfillUnits(12, new DateTime(2026, 12, 18, 11, 0, 0, DateTimeKind.Utc));

        Assert.Equal(28, offer.AvailableUnits);
    }

    [Fact]
    public void FulfillUnits_RejectsQuantityAboveRemainingCapacity()
    {
        var offer = ProducerSupplyOffer.Create(BusinessId.New(), ProductId.New(),
            10, 12.5m, "TRY", 3, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        Assert.Throws<InvalidOperationException>(() =>
            offer.FulfillUnits(11, new DateTime(2026, 12, 18, 11, 0, 0, DateTimeKind.Utc)));
    }
}

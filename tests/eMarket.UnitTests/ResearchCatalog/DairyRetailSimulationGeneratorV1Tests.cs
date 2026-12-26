using FluentAssertions;
using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class DairyRetailSimulationGeneratorV1Tests
{
    private static readonly DateOnly Start = new(2026, 1, 1);

    [Fact]
    public void Generate_ShouldPreserveDailyAndLotInventoryEquations()
    {
        var snapshot = CreateSnapshot();
        var profile = CreateProfile(
            initialInventory: 20,
            demand: 8,
            shelfLife: 30,
            reorderPoint: 5,
            targetQuantity: 20);

        var result = Generate(snapshot, profile, Start.AddDays(9));

        result.IsSynthetic.Should().BeTrue();
        result.DailyRecords.Should().HaveCount(10);

        foreach (var day in result.DailyRecords)
        {
            day.AvailableInventoryQuantity.Should().Be(
                day.OpeningInventoryQuantity +
                day.ReceivedQuantity -
                day.ExpiredWasteQuantity);

            day.ClosingInventoryQuantity.Should().Be(
                day.AvailableInventoryQuantity -
                day.RealizedSalesQuantity);

            day.LatentDemandQuantity.Should().Be(
                day.RealizedSalesQuantity +
                day.LostSalesQuantity);

            day.ClosingInventoryQuantity.Should().BeGreaterThanOrEqualTo(0);

            var movements = result.LotMovements
                .Where(x => x.Date == day.Date)
                .ToList();

            movements.Sum(x => x.ClosingLotQuantity)
                .Should().Be(day.ClosingInventoryQuantity);

            movements.Sum(x => x.SoldQuantity)
                .Should().Be(day.RealizedSalesQuantity);

            movements.Sum(x => x.ExpiredQuantity)
                .Should().Be(day.ExpiredWasteQuantity);

            movements.Sum(x => x.MarkdownSoldQuantity)
                .Should().Be(day.MarkdownSalesQuantity);
        }

        foreach (var movement in result.LotMovements)
        {
            movement.ClosingLotQuantity.Should().Be(
                movement.OpeningLotQuantity +
                movement.ReceivedQuantity -
                movement.SoldQuantity -
                movement.ExpiredQuantity);

            movement.MarkdownSoldQuantity.Should()
                .BeLessThanOrEqualTo(movement.SoldQuantity);

            movement.ClosingLotQuantity.Should().BeGreaterThanOrEqualTo(0);
        }

        for (var i = 1; i < result.DailyRecords.Count; i++)
        {
            result.DailyRecords[i].OpeningInventoryQuantity.Should()
                .Be(result.DailyRecords[i - 1].ClosingInventoryQuantity);
        }
    }

    [Fact]
    public void Generate_ShouldRespectExpectedAndActualSupplierArrivalDates()
    {
        var snapshot = CreateSnapshot();
        var profile = CreateProfile(
            initialInventory: 0,
            demand: 0,
            shelfLife: 20,
            reorderPoint: 0,
            targetQuantity: 10,
            leadTime: 2);

        var options = CreateOptions(
            Start,
            Start.AddDays(7),
            supplierDelay: 3);

        var result = new DairyRetailSimulationGeneratorV1().Generate(
            snapshot, [profile], options);

        var order = result.PurchaseOrders.Should()
            .ContainSingle().Subject;

        order.OrderDate.Should().Be(Start);
        order.ExpectedArrivalDate.Should().Be(Start.AddDays(2));
        order.ActualArrivalDate.Should().Be(Start.AddDays(5));
        order.LeadTimeDays.Should().Be(5);
        order.ReceivedQuantity.Should().Be(order.OrderedQuantity);

        var arrivalDay = result.DailyRecords.Single(
            x => x.Date == order.ActualArrivalDate);

        arrivalDay.ReceivedQuantity.Should().Be(order.ReceivedQuantity);

        result.DailyRecords
            .Where(x => x.Date < order.ActualArrivalDate)
            .Sum(x => x.ReceivedQuantity)
            .Should().Be(0);
    }

    [Fact]
    public void Generate_ShouldExpireLotAfterItsLastSellableDay()
    {
        var snapshot = CreateSnapshot();
        var profile = CreateProfile(
            initialInventory: 5,
            demand: 0,
            shelfLife: 2,
            reorderPoint: 0,
            targetQuantity: 5);

        var result = Generate(snapshot, profile, Start.AddDays(2));

        var initialLot = result.Lots.Single(
            x => x.LotId.EndsWith("-INITIAL", StringComparison.Ordinal));

        initialLot.ExpiryDate.Should().Be(Start);

        var firstDay = result.DailyRecords[0];
        var secondDay = result.DailyRecords[1];
        var thirdDay = result.DailyRecords[2];

        firstDay.ExpiredWasteQuantity.Should().Be(0);
        secondDay.ExpiredWasteQuantity.Should().Be(5);
        thirdDay.ExpiredWasteQuantity.Should().Be(0);

        secondDay.ClosingInventoryQuantity.Should().Be(0);

        result.LotMovements.Single(
            x => x.Date == Start.AddDays(1))
            .ExpiredQuantity.Should().Be(5);
    }

    private static DairyRetailSimulationDatasetV1 Generate(
        PublicCatalogSnapshot snapshot,
        DairyProductProfile profile,
        DateOnly toDate)
    {
        return new DairyRetailSimulationGeneratorV1(
            new FixedTimeProvider())
            .Generate(snapshot, [profile], CreateOptions(Start, toDate));
    }

    private static DairyRetailSimulationOptions CreateOptions(
        DateOnly from,
        DateOnly to,
        int supplierDelay = 0)
    {
        return new DairyRetailSimulationOptions
        {
            RandomSeed = 20261224,
            FromDate = from,
            ToDate = to,
            SupplierArrivalDelayDays = supplierDelay,
            AnnualTrendRate = 0,
            AnnualSeasonalityAmplitude = 0,
            MarkdownStartRemainingShelfLifeRatio = 0.25,
            MaximumMarkdownRate = 0.30m
        };
    }

    private static DairyProductProfile CreateProfile(
        int initialInventory,
        double demand,
        int shelfLife,
        int reorderPoint,
        int targetQuantity,
        int leadTime = 1)
    {
        return new DairyProductProfile
        {
            ExternalProductId = "milk-001",
            ExternalVariantId = "milk-001-1l",
            ProductName = "Test Milk 1L",
            CategoryPath = "Dairy / Milk",
            Family = DairyProductFamily.Milk,
            BaseUnitPrice = 68.95m,
            CurrencyCode = "TRY",
            AssumedShelfLifeDays = shelfLife,
            BaselineDailyDemand = demand,
            InitialInventoryUnits = initialInventory,
            ReorderPointUnits = reorderPoint,
            TargetOrderQuantity = targetQuantity,
            SupplierLeadTimeDays = leadTime,
            MinimumOrderQuantity = 5,
            OrderMultiple = 1
        };
    }

    private static PublicCatalogSnapshot CreateSnapshot()
    {
        return new PublicCatalogSnapshot
        {
            SnapshotId = "test-snapshot",
            ContentSha256 = new string('a', 64),
            SourceName = "Unit Test",
            SourceUrl = "https://example.com/catalog",
            CaptureMethod = "UnitTest",
            CapturedAtUtc = DateTimeOffset.UtcNow,
            ImportedAtUtc = DateTimeOffset.UtcNow,
            ProductCount = 1,
            Products =
            [
                new PublicCatalogProductSnapshot
                {
                    ExternalId = "milk-001",
                    Name = "Test Milk 1L",
                    CategoryPath = "Dairy / Milk",
                    Price = 68.95m,
                    CurrencyCode = "TRY",
                    Availability = CatalogAvailability.InStock,
                    Variants =
                    [
                        new PublicCatalogVariantSnapshot
                        {
                            ExternalId = "milk-001-1l",
                            Name = "1 L",
                            Price = 68.95m,
                            CurrencyCode = "TRY",
                            Availability = CatalogAvailability.InStock
                        }
                    ]
                }
            ]
        };
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    }
}


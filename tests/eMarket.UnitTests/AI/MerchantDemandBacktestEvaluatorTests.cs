using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;

namespace eMarket.UnitTests.AI;

public sealed class MerchantDemandBacktestEvaluatorTests
{
    [Fact]
    public void Evaluate_Should_UseChronologicalWindows_AndCompareWithLastValueBaseline()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var toUtc = fromUtc.AddDays(28);
        var productId = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();

        AddDaily(facts, productId, "Coffee", fromUtc, [1, 1, 1, 1, 1, 1, 7]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(7), [2, 2, 2, 2, 2, 2, 2]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(14), [4, 4, 4, 4, 4, 4, 4]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(21), [3, 3, 3, 3, 3, 3, 3]);

        var result = MerchantDemandBacktestEvaluator.Evaluate(facts, fromUtc, toUtc);

        result.EvaluationWindows.Should().Be(3);
        result.ProductsEvaluated.Should().Be(1);
        result.ProductWindowEvaluations.Should().Be(3);
        result.ActualUnits.Should().Be(63m);
        result.ForecastUnits.Should().Be(55m);
        result.MeanAbsoluteError.Should().Be(7.33m);
        result.WapePercent.Should().Be(34.92m);
        result.NaiveBaselineUnits.Should().Be(91m);
        result.NaiveBaselineWapePercent.Should().Be(88.89m);
        result.Products[0].NaiveBaselineMae.Should().Be(18.67m);
        result.StockoutCensoringEvaluated.Should().BeFalse();

        // Daily metrics use the same evaluation dates but score every day,
        // rather than scoring only the seven-day aggregate for each window.
        result.DailyMeanAbsoluteError.Should().Be(1.05m);
        result.DailyWapePercent.Should().Be(34.92m);
        result.NaiveBaselineDailyMeanAbsoluteError.Should().Be(2.67m);
        result.NaiveBaselineDailyWapePercent.Should().Be(88.89m);
    }

    [Fact]
    public void Evaluate_Should_CompareSeasonalNaiveAtDailyAndWindowGranularity()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();

        AddDaily(facts, productId, "Coffee", fromUtc, [1, 1, 1, 1, 1, 1, 7]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(7), [2, 2, 2, 2, 2, 2, 2]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(14), [4, 4, 4, 4, 4, 4, 4]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(21), [3, 3, 3, 3, 3, 3, 3]);

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts, fromUtc, fromUtc.AddDays(28));

        result.SeasonalNaiveBaselineAvailable.Should().BeTrue();
        result.SeasonalNaiveBaselineUnits.Should().Be(55m);
        result.SeasonalNaiveBaselineMae.Should().Be(7.33m);
        result.SeasonalNaiveBaselineWapePercent.Should().Be(34.92m);
        result.SeasonalNaiveDailyMeanAbsoluteError.Should().Be(1.52m);
        result.SeasonalNaiveDailyWapePercent.Should().Be(50.79m);

        result.Products[0].SeasonalNaiveBaselineUnits.Should().Be(55m);
        result.Products[0].SeasonalNaiveDailyMeanAbsoluteError.Should().Be(1.52m);
    }

    [Fact]
    public void Evaluate_Should_RepeatOnlyTheLastTrainingWeek_ForHorizonsLongerThanSevenDays()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();

        AddDaily(facts, productId, "Coffee", fromUtc, [1, 2, 3, 4, 5, 6, 7]);
        AddDaily(facts, productId, "Coffee", fromUtc.AddDays(7),
            [10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23]);

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts,
            fromUtc,
            fromUtc.AddDays(21),
            trainingDays: 7,
            horizonDays: 14,
            stepDays: 14);

        // The 14-day seasonal forecast repeats the seven observed training values:
        // (1 + 2 + 3 + 4 + 5 + 6 + 7) * 2 = 56.
        // It must not use actual evaluation values from days 8–14 as inputs.
        result.SeasonalNaiveBaselineUnits.Should().Be(56m);
        result.EvaluationWindows.Should().Be(1);
    }

    [Fact]
    public void Evaluate_Should_MarkSeasonalNaiveUnavailable_WhenTrainingWindowIsShorterThanSevenDays()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new[]
        {
            new MerchantProductDailySales(productId, "Tea", fromUtc, 4)
        };

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts,
            fromUtc,
            fromUtc.AddDays(10),
            trainingDays: 3,
            horizonDays: 7,
            stepDays: 7);

        result.SeasonalNaiveBaselineAvailable.Should().BeFalse();
        result.SeasonalNaiveBaselineUnits.Should().BeNull();
        result.SeasonalNaiveDailyMeanAbsoluteError.Should().BeNull();
    }

    [Fact]
    public void Evaluate_Should_ReturnNullWape_WhenEvaluationActualDemandIsZero()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = Enumerable.Range(0,14).Select(day =>
            new MerchantProductDailySales(productId, "Tea", fromUtc.AddDays(day), day == 2 ? 5 : 0)).ToArray();

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts, fromUtc, fromUtc.AddDays(14));

        result.WapePercent.Should().BeNull();
        result.DailyWapePercent.Should().BeNull();
        result.Products[0].WapePercent.Should().BeNull();
        result.Products[0].DailyWapePercent.Should().BeNull();
        result.ActualUnits.Should().Be(0m);
        result.ForecastUnits.Should().Be(5m);
    }

    [Fact]
    public void Evaluate_Should_RejectPeriodsThatAreNotWholeUtcDays()
    {
        var fromUtc = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var toUtc = fromUtc.AddDays(14);

        var act = () => MerchantDemandBacktestEvaluator.Evaluate(
            Array.Empty<MerchantProductDailySales>(), fromUtc, toUtc);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Evaluate_Should_RejectInsufficientHistory()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var act = () => MerchantDemandBacktestEvaluator.Evaluate(
            Array.Empty<MerchantProductDailySales>(), fromUtc, fromUtc.AddDays(13));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Evaluate_Should_RejectNegativeOrOutOfRangeFacts()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var negative = new[]
        {
            new MerchantProductDailySales(productId, "Sugar", fromUtc, -1)
        };
        var outsidePeriod = new[]
        {
            new MerchantProductDailySales(productId, "Sugar", fromUtc.AddDays(14), 2)
        };

        var negativeAct = () => MerchantDemandBacktestEvaluator.Evaluate(
            negative, fromUtc, fromUtc.AddDays(14));
        var outsideAct = () => MerchantDemandBacktestEvaluator.Evaluate(
            outsidePeriod, fromUtc, fromUtc.AddDays(14));

        negativeAct.Should().Throw<MerchantAnalyticsDataException>();
        outsideAct.Should().Throw<MerchantAnalyticsDataException>();
    }


    [Fact]
    public void Evaluate_Should_CalibrateEmpiricalSalesIntervals_OnlyFromEarlierOutOfSampleWindows()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();
        var pattern = new[] { 0, 2, 4, 6, 1, 3, 5 };

        for (var week = 0; week < 5; week++)
            AddDaily(facts, productId, "Coffee", fromUtc.AddDays(week * 7), pattern);

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts, fromUtc, fromUtc.AddDays(35), trainingDays: 7, horizonDays: 7, stepDays: 7);

        result.PredictionInterval80Evaluations.Should().BeGreaterThan(0);
        result.PredictionInterval80CoveragePercent.Should().NotBeNull();
        result.PredictionInterval80CoveragePercent.Should().BeInRange(0m, 100m);
        result.PredictionInterval80AverageWidthUnits.Should().NotBeNull();
        result.PredictionInterval80AverageWidthUnits.Should().BeGreaterThan(0m);
        result.PredictionIntervalMethod.Should().Contain("prior out-of-sample");
        result.StockoutCensoringEvaluated.Should().BeFalse();
    }

    [Fact]
    public void Evaluate_Should_NotLeakOverlappingPriorForecastDaysIntoIntervalCalibration()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();
        for (var day = 0; day < 24; day++)
            AddDaily(facts, productId, "Coffee", fromUtc.AddDays(day), [day % 6]);

        var result = MerchantDemandBacktestEvaluator.Evaluate(
            facts, fromUtc, fromUtc.AddDays(24), trainingDays: 7, horizonDays: 7, stepDays: 1);

        result.PredictionInterval80Evaluations.Should().Be(28);
        result.PredictionIntervalMethod.Should().Contain("prior out-of-sample");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(13)]
    public void MissingDayExcludesOnlyAffectedProduct(int missing)
    {
        var from = DateTime.UtcNow.Date.AddDays(-14);
        var complete = Guid.NewGuid();
        var sparse = Guid.NewGuid();
        var facts = new List<MerchantProductDailySales>();
        for (var i = 0; i < 14; i++)
        {
            facts.Add(new(complete,"Complete",from.AddDays(i),0));
            if (i != missing) facts.Add(new(sparse,"Sparse",from.AddDays(i),5));
        }
        var report = MerchantDemandBacktestEvaluator.Evaluate(facts,from,from.AddDays(14));
        Assert.Equal(complete,Assert.Single(report.Products).ProductId);
        Assert.Null(report.WapePercent);
    }

    private static void AddDaily(
        ICollection<MerchantProductDailySales> facts,
        Guid productId,
        string productName,
        DateTime start,
        IReadOnlyList<int> units)
    {
        for (var day = 0; day < units.Count; day++)
        {
            facts.Add(new MerchantProductDailySales(
                productId,
                productName,
                start.AddDays(day),
                units[day]));
        }
    }
}

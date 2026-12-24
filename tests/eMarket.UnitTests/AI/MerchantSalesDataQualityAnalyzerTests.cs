using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;

namespace eMarket.UnitTests.AI;

public sealed class MerchantSalesDataQualityAnalyzerTests
{
    [Fact]
    public void Analyze_Should_Accept_Reconciled_Facts_And_Report_Days_Without_Sales_Rows_As_Information()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var toUtc = new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);
        var summary = new MerchantSalesSummary(2, 5, 50m, 0m, 1);
        var dailySales = new[]
        {
            new MerchantDailySales(fromUtc, 1, 2, 20m),
            new MerchantDailySales(fromUtc.AddDays(2), 1, 3, 30m)
        };
        var productId = Guid.NewGuid();
        var productDailySales = new[]
        {
            new MerchantProductDailySales(productId, "Milk", fromUtc, 2),
            new MerchantProductDailySales(productId, "Milk", fromUtc.AddDays(2), 3)
        };
        var topProducts = new[]
        {
            new MerchantTopProduct(productId, "Milk", 5, 50m)
        };
        var signals = new[]
        {
            new MerchantProductSignal(Guid.NewGuid(), "Milk", 12, 5, 3)
        };

        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc, toUtc, summary, dailySales, productDailySales, topProducts, signals);

        report.IsValid.Should().BeTrue();
        report.CalendarDays.Should().Be(3);
        report.DaysWithSalesRows.Should().Be(2);
        report.DaysWithoutSalesRows.Should().Be(1);
        report.Diagnostics.Should().ContainSingle(x =>
            x.Code == "CALENDAR_DAYS_WITHOUT_SALES_ROWS" &&
            x.Severity == MerchantDataQualitySeverity.Information);
    }

    [Fact]
    public void Analyze_Should_Flag_Daily_Sales_That_Do_Not_Reconcile_With_Summary()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(2),
            new MerchantSalesSummary(1, 5, 50m, 0m, 1),
            new[] { new MerchantDailySales(fromUtc, 1, 4, 50m) },
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().ContainSingle(x =>
            x.Code == "DAILY_SALES_SUMMARY_MISMATCH" &&
            x.Severity == MerchantDataQualitySeverity.Error);
    }

    [Fact]
    public void Analyze_Should_Flag_Duplicate_Dates_And_Negative_Daily_Metrics()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(2),
            new MerchantSalesSummary(0, 0, 0m, 0m, 0),
            new[]
            {
                new MerchantDailySales(fromUtc, 0, 0, 0m),
                new MerchantDailySales(fromUtc, 0, -1, 0m)
            },
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().Contain(x => x.Code == "DUPLICATE_DAILY_SALES_DATE");
        report.Diagnostics.Should().Contain(x => x.Code == "NEGATIVE_DAILY_SALES_VALUE");
    }

    [Fact]
    public void Analyze_Should_Flag_Daily_Rows_Outside_The_Requested_Period()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(2),
            new MerchantSalesSummary(1, 1, 10m, 0m, 1),
            new[] { new MerchantDailySales(fromUtc.AddDays(2), 1, 1, 10m) },
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().ContainSingle(x =>
            x.Code == "DAILY_SALES_OUTSIDE_REPORTING_PERIOD");
    }

    [Fact]
    public void Analyze_Should_Flag_Invalid_And_Duplicate_Product_Signals()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(1),
            new MerchantSalesSummary(0, 0, 0m, 0m, 0),
            Array.Empty<MerchantDailySales>(),
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            new[]
            {
                new MerchantProductSignal(productId, "Milk", -1, 0, 0),
                new MerchantProductSignal(productId, "Milk", 2, 0, 0),
                new MerchantProductSignal(Guid.Empty, " ", 0, 0, 0)
            });

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().Contain(x => x.Code == "INVALID_PRODUCT_SIGNAL_IDENTITY");
        report.Diagnostics.Should().Contain(x => x.Code == "NEGATIVE_PRODUCT_SIGNAL_VALUE");
        report.Diagnostics.Should().Contain(x => x.Code == "DUPLICATE_PRODUCT_SIGNAL_ID");
    }


    [Fact]
    public void Analyze_Should_Flag_Duplicate_Invalid_And_Unreconciled_ProductDailySales()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(2),
            new MerchantSalesSummary(0, 3, 0m, 0m, 0),
            Array.Empty<MerchantDailySales>(),
            new[]
            {
                new MerchantProductDailySales(productId, "Milk", fromUtc, 2),
                new MerchantProductDailySales(productId, "Milk", fromUtc, 2),
                new MerchantProductDailySales(Guid.Empty, " ", fromUtc.AddDays(3), -1)
            },
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().Contain(x => x.Code == "DUPLICATE_PRODUCT_DAILY_SALES_DATE");
        report.Diagnostics.Should().Contain(x => x.Code == "INVALID_PRODUCT_DAILY_SALES_FACT");
        report.Diagnostics.Should().Contain(x => x.Code == "PRODUCT_DAILY_SALES_OUTSIDE_REPORTING_PERIOD");
        report.Diagnostics.Should().Contain(x => x.Code == "PRODUCT_DAILY_SALES_SUMMARY_MISMATCH");
    }

    [Fact]
    public void Analyze_Should_Reject_NonUtc_Or_Reversed_Reporting_Periods()
    {
        var fromUtc = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
        var report = MerchantSalesDataQualityAnalyzer.Analyze(
            fromUtc,
            fromUtc.AddDays(-1),
            new MerchantSalesSummary(0, 0, 0m, 0m, 0),
            Array.Empty<MerchantDailySales>(),
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        report.IsValid.Should().BeFalse();
        report.Diagnostics.Should().ContainSingle(x =>
            x.Code == "INVALID_REPORTING_PERIOD");

        var nonUtcReport = MerchantSalesDataQualityAnalyzer.Analyze(
            DateTime.SpecifyKind(fromUtc, DateTimeKind.Unspecified),
            fromUtc.AddDays(1),
            new MerchantSalesSummary(0, 0, 0m, 0m, 0),
            Array.Empty<MerchantDailySales>(),
            Array.Empty<MerchantProductDailySales>(),
            Array.Empty<MerchantTopProduct>(),
            Array.Empty<MerchantProductSignal>());

        nonUtcReport.IsValid.Should().BeFalse();
        nonUtcReport.Diagnostics.Should().ContainSingle(x =>
            x.Code == "INVALID_REPORTING_PERIOD");
    }
}

using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.AI.Merchant;

public enum MerchantDataQualitySeverity
{
    Information = 0,
    Warning = 1,
    Error = 2
}

public sealed record MerchantDataQualityDiagnostic(
    string Code,
    MerchantDataQualitySeverity Severity,
    string Message,
    int AffectedRecords);

public sealed record MerchantSalesDataQualityReport(
    DateTime FromUtc,
    DateTime ToUtc,
    int CalendarDays,
    int DaysWithSalesRows,
    int DaysWithoutSalesRows,
    IReadOnlyList<MerchantDataQualityDiagnostic> Diagnostics)
{
    public bool IsValid =>
        Diagnostics.All(x => x.Severity != MerchantDataQualitySeverity.Error);
}

/// <summary>
/// Performs read-only quality checks over the existing merchant analytics facts.
/// This analyzer does not change sales, inventory, or forecasting behavior.
/// </summary>
public static class MerchantSalesDataQualityAnalyzer
{
    public static MerchantSalesDataQualityReport Analyze(
        DateTime fromUtc,
        DateTime toUtc,
        MerchantSalesSummary summary,
        IReadOnlyList<MerchantDailySales> dailySales,
        IReadOnlyList<MerchantProductDailySales> productDailySales,
        IReadOnlyList<MerchantTopProduct> topProducts,
        IReadOnlyList<MerchantProductSignal> productSignals)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(dailySales);
        ArgumentNullException.ThrowIfNull(productDailySales);
        ArgumentNullException.ThrowIfNull(topProducts);
        ArgumentNullException.ThrowIfNull(productSignals);

        var diagnostics = new List<MerchantDataQualityDiagnostic>();

        void Add(string code, MerchantDataQualitySeverity severity, string message, int count = 1)
        {
            diagnostics.Add(new MerchantDataQualityDiagnostic(code, severity, message, count));
        }

        if (fromUtc.Kind != DateTimeKind.Utc ||
            toUtc.Kind != DateTimeKind.Utc ||
            fromUtc >= toUtc)
        {
            Add(
                "INVALID_REPORTING_PERIOD",
                MerchantDataQualitySeverity.Error,
                "The reporting period must have UTC boundaries and a start earlier than its end.");

            return new MerchantSalesDataQualityReport(
                fromUtc,
                toUtc,
                0,
                0,
                0,
                diagnostics);
        }

        if (summary.PaidOrdersCount < 0 ||
            summary.TotalUnitsSold < 0 ||
            summary.TotalRevenue < 0 ||
            summary.TotalDiscount < 0)
        {
            Add(
                "NEGATIVE_SALES_SUMMARY_VALUE",
                MerchantDataQualitySeverity.Error,
                "Sales summary contains a negative count or monetary amount.");
        }

        var duplicateDays = dailySales
            .GroupBy(x => x.Date.Date)
            .Where(x => x.Count() > 1)
            .ToArray();

        if (duplicateDays.Length > 0)
        {
            Add(
                "DUPLICATE_DAILY_SALES_DATE",
                MerchantDataQualitySeverity.Error,
                "More than one daily sales row exists for the same calendar date.",
                duplicateDays.Sum(x => x.Count() - 1));
        }

        var firstCalendarDay = fromUtc.Date;
        var lastCalendarDay = toUtc.AddTicks(-1).Date;

        // Daily aggregates contain a calendar date, not the original order timestamp.
        // Validate against inclusive calendar boundaries derived from the UTC interval.
        var outsidePeriod = dailySales
            .Where(x => x.Date.Date < firstCalendarDay || x.Date.Date > lastCalendarDay)
            .ToArray();

        if (outsidePeriod.Length > 0)
        {
            Add(
                "DAILY_SALES_OUTSIDE_REPORTING_PERIOD",
                MerchantDataQualitySeverity.Error,
                "Daily sales contains calendar dates outside the requested reporting period.",
                outsidePeriod.Length);
        }

        var negativeDailyRows = dailySales
            .Where(x =>
                x.OrdersCount < 0 ||
                x.UnitsSold < 0 ||
                x.Revenue < 0)
            .ToArray();

        if (negativeDailyRows.Length > 0)
        {
            Add(
                "NEGATIVE_DAILY_SALES_VALUE",
                MerchantDataQualitySeverity.Error,
                "Daily sales contains a negative order count, unit count, or revenue.",
                negativeDailyRows.Length);
        }

        if (dailySales.Sum(x => x.UnitsSold) != summary.TotalUnitsSold ||
            dailySales.Sum(x => x.Revenue) != summary.TotalRevenue ||
            dailySales.Sum(x => x.OrdersCount) != summary.PaidOrdersCount)
        {
            Add(
                "DAILY_SALES_SUMMARY_MISMATCH",
                MerchantDataQualitySeverity.Error,
                "Daily sales totals do not reconcile with the sales summary.");
        }

        var duplicateProductDays = productDailySales
            .GroupBy(x => new { x.ProductId, Day = x.Date.Date })
            .Where(x => x.Count() > 1)
            .ToArray();

        if (duplicateProductDays.Length > 0)
        {
            Add(
                "DUPLICATE_PRODUCT_DAILY_SALES_DATE",
                MerchantDataQualitySeverity.Error,
                "More than one product-level sales row exists for the same product and calendar date.",
                duplicateProductDays.Sum(x => x.Count() - 1));
        }

        var invalidProductDailyRows = productDailySales
            .Where(x =>
                x.ProductId == Guid.Empty ||
                string.IsNullOrWhiteSpace(x.ProductName) ||
                x.UnitsSold < 0)
            .ToArray();

        if (invalidProductDailyRows.Length > 0)
        {
            Add(
                "INVALID_PRODUCT_DAILY_SALES_FACT",
                MerchantDataQualitySeverity.Error,
                "Product-level daily sales contains an empty product ID, missing name, or negative units.",
                invalidProductDailyRows.Length);
        }

        var productDailyOutsidePeriod = productDailySales
            .Where(x => x.Date.Date < firstCalendarDay || x.Date.Date > lastCalendarDay)
            .ToArray();

        if (productDailyOutsidePeriod.Length > 0)
        {
            Add(
                "PRODUCT_DAILY_SALES_OUTSIDE_REPORTING_PERIOD",
                MerchantDataQualitySeverity.Error,
                "Product-level daily sales contains calendar dates outside the requested reporting period.",
                productDailyOutsidePeriod.Length);
        }

        if (productDailySales.Sum(x => x.UnitsSold) != summary.TotalUnitsSold)
        {
            Add(
                "PRODUCT_DAILY_SALES_SUMMARY_MISMATCH",
                MerchantDataQualitySeverity.Error,
                "Product-level daily sales units do not reconcile with the sales summary.");
        }

        var invalidTopProducts = topProducts
            .Where(x =>
                x.ProductId == Guid.Empty ||
                string.IsNullOrWhiteSpace(x.ProductName) ||
                x.QuantitySold < 0 ||
                x.Revenue < 0)
            .ToArray();

        if (invalidTopProducts.Length > 0)
        {
            Add(
                "INVALID_TOP_PRODUCT_FACT",
                MerchantDataQualitySeverity.Error,
                "Top-product facts contain an empty product ID, missing name, or negative metric.",
                invalidTopProducts.Length);
        }

        if (topProducts.Sum(x => x.QuantitySold) > summary.TotalUnitsSold)
        {
            Add(
                "TOP_PRODUCT_UNITS_EXCEED_TOTAL",
                MerchantDataQualitySeverity.Error,
                "Top-product units exceed the total units sold in the reporting period.");
        }

        var duplicateTopProducts = topProducts
            .Where(x => x.ProductId != Guid.Empty)
            .GroupBy(x => x.ProductId)
            .Where(x => x.Count() > 1)
            .ToArray();

        if (duplicateTopProducts.Length > 0)
        {
            Add(
                "DUPLICATE_TOP_PRODUCT_ID",
                MerchantDataQualitySeverity.Warning,
                "A product appears more than once in the top-product facts.",
                duplicateTopProducts.Sum(x => x.Count() - 1));
        }

        var invalidSignals = productSignals
            .Where(x =>
                x.ProductId == Guid.Empty ||
                string.IsNullOrWhiteSpace(x.ProductName))
            .ToArray();

        if (invalidSignals.Length > 0)
        {
            Add(
                "INVALID_PRODUCT_SIGNAL_IDENTITY",
                MerchantDataQualitySeverity.Error,
                "Product signals contain an empty product ID or missing product name.",
                invalidSignals.Length);
        }

        var negativeSignals = productSignals
            .Where(x =>
                x.AvailableStock < 0 ||
                x.UnitsLast30Days < 0 ||
                x.UnitsPrevious30Days < 0)
            .ToArray();

        if (negativeSignals.Length > 0)
        {
            Add(
                "NEGATIVE_PRODUCT_SIGNAL_VALUE",
                MerchantDataQualitySeverity.Error,
                "Product signals contain negative stock or sales units.",
                negativeSignals.Length);
        }

        var duplicateSignals = productSignals
            .Where(x => x.ProductId != Guid.Empty)
            .GroupBy(x => x.ProductId)
            .Where(x => x.Count() > 1)
            .ToArray();

        if (duplicateSignals.Length > 0)
        {
            Add(
                "DUPLICATE_PRODUCT_SIGNAL_ID",
                MerchantDataQualitySeverity.Error,
                "More than one inventory signal exists for the same product ID.",
                duplicateSignals.Sum(x => x.Count() - 1));
        }

        var calendarDays = (lastCalendarDay - firstCalendarDay).Days + 1;
        var datesWithSalesRows = dailySales
            .Select(x => x.Date.Date)
            .Where(x => x >= firstCalendarDay && x <= lastCalendarDay)
            .ToHashSet();

        var daysWithoutSalesRows = Math.Max(0, calendarDays - datesWithSalesRows.Count);

        if (daysWithoutSalesRows > 0)
        {
            Add(
                "CALENDAR_DAYS_WITHOUT_SALES_ROWS",
                MerchantDataQualitySeverity.Information,
                "Some calendar dates have no daily sales row. The current analytics query emits dates with sales only, so this cannot distinguish true zero sales from missing source data.",
                daysWithoutSalesRows);
        }

        return new MerchantSalesDataQualityReport(
            fromUtc,
            toUtc,
            calendarDays,
            datesWithSalesRows.Count,
            daysWithoutSalesRows,
            diagnostics);
    }
}

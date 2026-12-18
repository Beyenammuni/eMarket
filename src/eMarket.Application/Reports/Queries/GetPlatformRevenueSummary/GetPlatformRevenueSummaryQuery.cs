using MediatR;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Reports.Queries.GetPlatformRevenueSummary;

public sealed record GetPlatformRevenueSummaryQuery(
    DateTime FromUtc,
    DateTime ToUtc) : IRequest<Result<PlatformRevenueSummaryResponse>>;

public sealed record PlatformRevenueCategorySummary(
    string Category,
    string Currency,
    int Entries,
    decimal GrossTransactionValue,
    decimal RecognizedRevenue,
    decimal ReversedRevenue,
    decimal NetRevenue);

public sealed record PlatformRevenueCurrencySummary(
    string Currency,
    decimal GrossTransactionValue,
    decimal RecognizedRevenue,
    decimal ReversedRevenue,
    decimal NetRevenue);

public sealed record PlatformRevenueSummaryResponse(
    DateTime FromUtc,
    DateTime ToUtc,
    int EntryCount,
    IReadOnlyCollection<PlatformRevenueCategorySummary> ByCategory,
    IReadOnlyCollection<PlatformRevenueCurrencySummary> ByCurrency);

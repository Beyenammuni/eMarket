using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Reports.Queries.GetPlatformRevenueSummary;

public sealed class GetPlatformRevenueSummaryQueryHandler
    : IRequestHandler<GetPlatformRevenueSummaryQuery, Result<PlatformRevenueSummaryResponse>>
{
    private readonly IReportsDbContext _db;

    public GetPlatformRevenueSummaryQueryHandler(IReportsDbContext db) => _db = db;

    public async Task<Result<PlatformRevenueSummaryResponse>> Handle(
        GetPlatformRevenueSummaryQuery request,
        CancellationToken cancellationToken)
    {
        if (request.FromUtc.Kind != DateTimeKind.Utc ||
            request.ToUtc.Kind != DateTimeKind.Utc ||
            request.FromUtc >= request.ToUtc ||
            request.ToUtc - request.FromUtc > TimeSpan.FromDays(366))
        {
            return Result<PlatformRevenueSummaryResponse>.Failure(
                new Error("Revenue.InvalidDateRange",
                    "Provide a valid UTC date range no longer than 366 days."));
        }

        var entries = await _db.PlatformRevenueLedgerEntries
            .AsNoTracking()
            .Where(x => x.CreatedAtUtc >= request.FromUtc && x.CreatedAtUtc < request.ToUtc)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        static decimal Net(IEnumerable<PlatformRevenueLedgerEntry> rows) =>
            rows.Sum(x => x.Kind == PlatformRevenueEntryKind.Reversal
                ? -x.PlatformRevenueAmount
                : x.PlatformRevenueAmount);

        var byCategory = entries
            .GroupBy(x => new { x.Category, x.Currency })
            .OrderBy(x => x.Key.Currency)
            .ThenBy(x => x.Key.Category)
            .Select(group => new PlatformRevenueCategorySummary(
                group.Key.Category.ToString(),
                group.Key.Currency,
                group.Count(),
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Recognition)
                    .Sum(x => x.GrossTransactionAmount),
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Recognition)
                    .Sum(x => x.PlatformRevenueAmount),
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Reversal)
                    .Sum(x => x.PlatformRevenueAmount),
                Net(group)))
            .ToArray();

        var byCurrency = entries
            .GroupBy(x => x.Currency)
            .OrderBy(x => x.Key)
            .Select(group => new PlatformRevenueCurrencySummary(
                group.Key,
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Recognition)
                    .Sum(x => x.GrossTransactionAmount),
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Recognition)
                    .Sum(x => x.PlatformRevenueAmount),
                group.Where(x => x.Kind == PlatformRevenueEntryKind.Reversal)
                    .Sum(x => x.PlatformRevenueAmount),
                Net(group)))
            .ToArray();

        return Result<PlatformRevenueSummaryResponse>.Success(
            new PlatformRevenueSummaryResponse(
                request.FromUtc,
                request.ToUtc,
                entries.Count,
                byCategory,
                byCurrency));
    }
}

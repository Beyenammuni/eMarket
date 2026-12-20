using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Admin.Queries.GetPendingBusinesses;

internal sealed class GetPendingBusinessesHandler
    : IRequestHandler<GetPendingBusinessesQuery, Result<GetPendingBusinessesResponse>>
{
    private const int MaximumPageSize = 100;
    private readonly IBusinessDbContext _context;

    public GetPendingBusinessesHandler(IBusinessDbContext context)
    {
        _context = context;
    }

    public async Task<Result<GetPendingBusinessesResponse>> Handle(
        GetPendingBusinessesQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, MaximumPageSize);

        var pendingBusinesses = _context.Businesses
            .AsNoTracking()
            .Where(b => b.Status == BusinessStatus.Pending && !b.IsApproved);

        var totalCount = await pendingBusinesses.CountAsync(cancellationToken);
        var items = await pendingBusinesses
            .OrderBy(b => b.CreatedAt)
            .ThenBy(b => b.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new PendingBusinessListItem(
                b.Id.Value,
                b.Name.Value,
                b.Type.Id,
                b.Type.Name,
                b.CreatedAt,
                b.IsApproved))
            .ToListAsync(cancellationToken);

        return Result<GetPendingBusinessesResponse>.Success(
            new GetPendingBusinessesResponse(page, pageSize, totalCount, items));
    }
}

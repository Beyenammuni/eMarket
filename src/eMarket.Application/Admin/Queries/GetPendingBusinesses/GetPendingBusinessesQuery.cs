using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Admin.Queries.GetPendingBusinesses;

public sealed record GetPendingBusinessesQuery(int Page = 1, int PageSize = 20)
    : IRequest<Result<GetPendingBusinessesResponse>>;

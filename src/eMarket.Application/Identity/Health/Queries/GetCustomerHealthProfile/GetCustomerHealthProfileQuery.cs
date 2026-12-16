using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Queries.GetCustomerHealthProfile;

public sealed record GetCustomerHealthProfileQuery
    : IRequest<Result<CustomerHealthProfileResponse>>;

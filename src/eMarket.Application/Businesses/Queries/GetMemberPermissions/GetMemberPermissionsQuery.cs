using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Businesses.Queries.GetMemberPermissions;

public sealed record GetMemberPermissionsQuery(
    Guid BusinessId,
    Guid UserId)
    : IRequest<Result<IReadOnlyCollection<MemberPermissionResponse>>>;

public sealed record MemberPermissionResponse(
    string Permission,
    bool? IsGranted);

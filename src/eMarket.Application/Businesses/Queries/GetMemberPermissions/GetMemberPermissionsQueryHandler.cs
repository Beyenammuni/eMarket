using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Businesses.Queries.GetMemberPermissions;

internal sealed class GetMemberPermissionsQueryHandler
    : IRequestHandler<GetMemberPermissionsQuery, Result<IReadOnlyCollection<MemberPermissionResponse>>>
{
    private readonly IBusinessRepository _businessRepository;
    private readonly IBusinessDbContext _businessDbContext;
    private readonly ICurrentUser _currentUser;
    private readonly ISellerPlanFeatureService _sellerPlanFeatureService;

    public GetMemberPermissionsQueryHandler(
        IBusinessRepository businessRepository,
        IBusinessDbContext businessDbContext,
        ICurrentUser currentUser,
        ISellerPlanFeatureService sellerPlanFeatureService)
    {
        _businessRepository = businessRepository;
        _businessDbContext = businessDbContext;
        _currentUser = currentUser;
        _sellerPlanFeatureService = sellerPlanFeatureService;
    }

    public async Task<Result<IReadOnlyCollection<MemberPermissionResponse>>> Handle(
        GetMemberPermissionsQuery request,
        CancellationToken cancellationToken)
    {
        var businessId = BusinessId.Create(request.BusinessId);
        var currentUserId = _currentUser.UserId;

        if (currentUserId is null)
            return Result<IReadOnlyCollection<MemberPermissionResponse>>.Failure(
                BusinessErrors.UserNotAuthenticated);

        var currentMember = await _businessRepository.GetMemberAsync(
            businessId,
            currentUserId,
            cancellationToken);

        if (currentMember is null || currentMember.Role != BusinessRole.Owner)
            return Result<IReadOnlyCollection<MemberPermissionResponse>>.Failure(
                BusinessErrors.NotOwner);

        var hasFeature = await _sellerPlanFeatureService.HasFeatureAsync(
            request.BusinessId,
            SellerPlanFeatureCodes.Staff.AdvancedManagement,
            cancellationToken);

        if (!hasFeature)
            return Result<IReadOnlyCollection<MemberPermissionResponse>>.Failure(
                BusinessErrors.Forbidden);

        var targetMember = await _businessRepository.GetMemberAsync(
            businessId,
            UserId.Create(request.UserId),
            cancellationToken);

        if (targetMember is null)
            return Result<IReadOnlyCollection<MemberPermissionResponse>>.Failure(
                BusinessErrors.MemberNotFound);

        if (targetMember.Role == BusinessRole.Owner)
            return Result<IReadOnlyCollection<MemberPermissionResponse>>.Failure(
                BusinessErrors.Forbidden);

        var overrides = await _businessDbContext.BusinessMemberPermissions
            .AsNoTracking()
            .Where(x => x.BusinessMemberId == targetMember.Id)
            .ToDictionaryAsync(x => x.Permission, x => (bool?)x.IsGranted, cancellationToken);

        IReadOnlyCollection<MemberPermissionResponse> result =
            StaffPermissionPolicy.GetAssignablePermissions()
                .OrderBy(permission => permission)
                .Select(permission => new MemberPermissionResponse(
                    permission,
                    overrides.TryGetValue(permission, out var isGranted) ? isGranted : null))
                .ToArray();

        return Result<IReadOnlyCollection<MemberPermissionResponse>>.Success(result);
    }
}

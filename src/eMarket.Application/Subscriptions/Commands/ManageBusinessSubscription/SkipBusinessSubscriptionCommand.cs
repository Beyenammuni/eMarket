using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Subscriptions.Commands.ManageBusinessSubscription;

public sealed record SkipBusinessSubscriptionCommand(
    Guid BusinessId,
    Guid SubscriptionId)
    : IRequest<Result<SkipBusinessSubscriptionResponse>>;

public sealed record SkipBusinessSubscriptionResponse(
    Guid SubscriptionId,
    DateTime NextDeliveryDate);

internal sealed class SkipBusinessSubscriptionCommandHandler(
    ISubscriptionDbContext context,
    IBusinessAuthorization businessAuthorization)
    : IRequestHandler<SkipBusinessSubscriptionCommand, Result<SkipBusinessSubscriptionResponse>>
{
    public async Task<Result<SkipBusinessSubscriptionResponse>> Handle(
        SkipBusinessSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = BusinessId.Create(request.BusinessId);
        var hasPermission = await businessAuthorization.HasPermissionAsync(
            businessId,
            Permissions.Subscriptions.Skip,
            cancellationToken);

        if (!hasPermission)
            return Result<SkipBusinessSubscriptionResponse>.Failure(BusinessErrors.Forbidden);

        var subscription = await context.Subscriptions.FirstOrDefaultAsync(
            x => x.Id == SubscriptionId.Create(request.SubscriptionId) &&
                 x.BusinessId == businessId,
            cancellationToken);

        if (subscription is null)
            return Result<SkipBusinessSubscriptionResponse>.Failure(SubscriptionErrors.NotFound);

        var result = subscription.SkipNextDelivery();
        if (result.IsFailure)
            return Result<SkipBusinessSubscriptionResponse>.Failure(result.Error);

        await context.SaveChangesAsync(cancellationToken);
        return Result<SkipBusinessSubscriptionResponse>.Success(
            new SkipBusinessSubscriptionResponse(
                subscription.Id.Value,
                subscription.NextDeliveryDate));
    }
}

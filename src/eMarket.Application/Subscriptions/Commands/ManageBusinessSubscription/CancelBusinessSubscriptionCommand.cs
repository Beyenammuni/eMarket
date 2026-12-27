using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Subscriptions.Commands.ManageBusinessSubscription;

using eMarket.Application.Common.Interfaces.Payments;

public sealed record CancelBusinessSubscriptionCommand(
    Guid BusinessId,
    Guid SubscriptionId)
    : IRequest<Result>;

internal sealed class CancelBusinessSubscriptionCommandHandler(
    ISubscriptionDbContext context,
    IBusinessAuthorization businessAuthorization,
    ISubscriptionPaymentGateway paymentGateway)
    : IRequestHandler<CancelBusinessSubscriptionCommand, Result>
{
    public async Task<Result> Handle(
        CancelBusinessSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = BusinessId.Create(request.BusinessId);
        var hasPermission = await businessAuthorization.HasPermissionAsync(
            businessId,
            Permissions.Subscriptions.Cancel,
            cancellationToken);

        if (!hasPermission)
            return Result.Failure(BusinessErrors.Forbidden);

        var subscription = await context.Subscriptions.FirstOrDefaultAsync(
            x => x.Id == SubscriptionId.Create(request.SubscriptionId) &&
                 x.BusinessId == businessId,
            cancellationToken);

        if (subscription is null)
            return Result.Failure(SubscriptionErrors.NotFound);

        if (subscription.Status == SubscriptionStatus.Cancelled)
            return Result.Failure(SubscriptionErrors.AlreadyCancelled);

        if (subscription.Status == SubscriptionStatus.Active &&
            string.IsNullOrWhiteSpace(subscription.IyzicoSubscriptionReferenceCode))
        {
            return Result.Failure(new Error(
                "Subscription.ProviderReferenceMissing",
                "The active recurring subscription has no verified iyzico reference. Cancellation was not marked locally."));
        }

        if (!string.IsNullOrWhiteSpace(subscription.IyzicoSubscriptionReferenceCode))
        {
            var providerResult = await paymentGateway.CancelAsync(
                subscription.IyzicoSubscriptionReferenceCode,
                cancellationToken);

            if (!providerResult.IsSuccess)
            {
                return Result.Failure(new Error(
                    "Subscription.ProviderCancellationFailed",
                    providerResult.Error ?? "The payment provider could not cancel this subscription."));
            }
        }

        var cancelResult = subscription.Cancel();
        if (cancelResult.IsFailure)
            return cancelResult;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

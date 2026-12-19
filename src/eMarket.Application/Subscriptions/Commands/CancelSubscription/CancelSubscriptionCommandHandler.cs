using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Subscriptions.Commands.CancelSubscription;

internal sealed class CancelSubscriptionCommandHandler(
    ISubscriptionDbContext context,
    ICurrentUser user,
    ISubscriptionPaymentGateway paymentGateway)
    : IRequestHandler<CancelSubscriptionCommand, Result>
{
    public async Task<Result> Handle(
        CancelSubscriptionCommand request,
        CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated || user.UserId is null)
        {
            return Result.Failure(
                new Error("Auth.Unauthorized", "User is not authenticated."));
        }

        var subscription = await context.Subscriptions
            .FirstOrDefaultAsync(
                x => x.Id == SubscriptionId.Create(request.SubscriptionId) &&
                     x.UserId == user.UserId,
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

        // Cancel the provider-side recurring charge before changing local state.
        // If the provider rejects the request, keep the local subscription active
        // so the customer is not shown a cancellation that did not take effect.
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

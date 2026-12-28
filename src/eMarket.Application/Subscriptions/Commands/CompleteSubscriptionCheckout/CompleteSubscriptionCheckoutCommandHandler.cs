using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Subscriptions.Commands.CompleteSubscriptionCheckout;

internal sealed class CompleteSubscriptionCheckoutCommandHandler
    : IRequestHandler<CompleteSubscriptionCheckoutCommand, Result>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly ISubscriptionDbContext _subscriptionContext;
    private readonly ISubscriptionPaymentGateway _paymentGateway;
    private readonly IUnitOfWork _unitOfWork;

    public CompleteSubscriptionCheckoutCommandHandler(
        IPaymentRepository paymentRepository,
        ISubscriptionDbContext subscriptionContext,
        ISubscriptionPaymentGateway paymentGateway,
        IUnitOfWork unitOfWork)
    {
        _paymentRepository = paymentRepository;
        _subscriptionContext = subscriptionContext;
        _paymentGateway = paymentGateway;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> Handle(
        CompleteSubscriptionCheckoutCommand request,
        CancellationToken cancellationToken)
    {
        var payment = await _paymentRepository.GetByIdAsync(
            PaymentId.Create(request.PaymentId),
            cancellationToken);

        if (payment is null)
        {
            return Result.Failure(
                PaymentErrors.NotFound);
        }
        if (payment.Status == PaymentStatus.Succeeded)
        {
            return Result.Success();
        }

        if (payment.SubscriptionId is null)
        {
            return Result.Failure(
                SubscriptionErrors.NotFound);
        }

        var subscription =
            await _subscriptionContext.Subscriptions
                .FirstOrDefaultAsync(
                    x => x.Id == SubscriptionId.Create(
                        payment.SubscriptionId.Value),
                    cancellationToken);

        if (subscription is null)
        {
            return Result.Failure(
                SubscriptionErrors.NotFound);
        }

        var checkoutResult =
            await _paymentGateway.GetCheckoutResultAsync(
                request.Token,
                cancellationToken);

        if (!checkoutResult.IsSuccess ||
    checkoutResult.PaymentId != request.PaymentId ||
    string.IsNullOrWhiteSpace(
        checkoutResult.SubscriptionReferenceCode) ||
    string.IsNullOrWhiteSpace(
        checkoutResult.PricingPlanReferenceCode) ||
    string.IsNullOrWhiteSpace(
        checkoutResult.CustomerReferenceCode) ||
        !string.Equals(
    checkoutResult.PricingPlanReferenceCode,
    subscription.IyzicoPricingPlanReferenceCode,
    StringComparison.Ordinal) ||
    !string.Equals(
        checkoutResult.SubscriptionStatus,
        "ACTIVE",
        StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                SubscriptionErrors.NotActive);
        }

        var referenceResult =
            subscription.SetIyzicoSubscriptionReference(
                checkoutResult.SubscriptionReferenceCode);

        if (referenceResult.IsFailure)
            return referenceResult;

        var paymentResult = payment.MarkAsSucceeded(
            "iyzico",
            checkoutResult.SubscriptionReferenceCode);

        if (paymentResult.IsFailure)
            return paymentResult;

        // A customer may cancel while the hosted checkout is still open.
        // If the provider activates the recurring subscription before the
        // callback arrives, immediately cancel it remotely and keep the
        // local subscription cancelled instead of reactivating it.
        if (subscription.Status == SubscriptionStatus.Cancelled)
        {
            var cancellationResult = await _paymentGateway.CancelAsync(
                checkoutResult.SubscriptionReferenceCode,
                cancellationToken);

            if (!cancellationResult.IsSuccess)
            {
                return Result.Failure(new Error(
                    "Subscription.ProviderCancellationFailed",
                    cancellationResult.Error ??
                    "The cancelled checkout could not be stopped at the payment provider."));
            }

            return await SaveChangesSafelyAsync(cancellationToken);
        }

        var activationResult = subscription.Activate();
        if (activationResult.IsFailure)
            return activationResult;

        return await SaveChangesSafelyAsync(cancellationToken);
    }

    private async Task<Result> SaveChangesSafelyAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent callback committed first. Do not replay side effects;
            // a retry will observe the durable payment state.
            return Result.Failure(new Error(
                "Payment.ConfirmationInProgress",
                "Another payment confirmation was committed concurrently. Retry the status check."));
        }
    }
}

using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Reports.Commands.AskMerchantAiQuestion;

internal sealed class AskMerchantAiQuestionCommandHandler(
    ICurrentUser currentUser,
    IBusinessAuthorization businessAuthorization,
    ISellerPlanFeatureService featureService,
    IMerchantAiUsageQuota usageQuota,
    MerchantAiAssistant assistant)
    : IRequestHandler<AskMerchantAiQuestionCommand, Result<MerchantAiChatResponse>>
{
    public async Task<Result<MerchantAiChatResponse>> Handle(
        AskMerchantAiQuestionCommand request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.AuthenticationRequired", "Authentication is required."));
        }

        if (request.BusinessId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Question) ||
            request.Question.Length > 1000)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.InvalidRequest", "A business and a question of up to 1000 characters are required."));
        }

        var businessId = BusinessId.Create(request.BusinessId);
        var hasPermission = await businessAuthorization.HasPermissionAsync(
            businessId,
            Permissions.Business.View,
            cancellationToken);

        if (!hasPermission)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.Access.Forbidden", "The user cannot access this business."));
        }

        var hasFeature = await featureService.HasFeatureAsync(
            request.BusinessId,
            SellerPlanFeatureCodes.AI.MerchantAssistant,
            cancellationToken);

        if (!hasFeature)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.ProFeatureRequired", "The merchant AI assistant requires an active PRO subscription."));
        }

        var now = DateTime.UtcNow;
        var toUtc = request.ToUtc ?? now;
        var fromUtc = request.FromUtc ?? toUtc.AddDays(-30);

        if (fromUtc.Kind != DateTimeKind.Utc ||
            toUtc.Kind != DateTimeKind.Utc ||
            fromUtc >= toUtc ||
            toUtc > now.AddMinutes(1) ||
            toUtc - fromUtc > TimeSpan.FromDays(366))
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.Report.Period.Invalid", "The reporting period is invalid."));
        }

        if (currentUser.UserId is null)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.AuthenticationRequired", "A valid user identity is required."));
        }

        var quotaGranted = await usageQuota.TryAcquireAsync(
            currentUser.UserId.Value,
            limit: 30,
            window: TimeSpan.FromHours(1),
            cancellationToken);

        if (!quotaGranted)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.UsageLimitExceeded", "The merchant AI limit is 30 requests per user per hour."));
        }

        try
        {
            var answer = await assistant.AskAsync(
                request.BusinessId,
                request.BranchId,
                fromUtc,
                toUtc,
                request.Question,
                cancellationToken);

            return Result<MerchantAiChatResponse>.Success(answer);
        }
        catch (MerchantBranchScopeException ex)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.InvalidBranch", ex.Message));
        }
        catch (MerchantCurrencyAggregationException ex)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.Report.CurrencyMismatch", ex.Message));
        }
        catch (MerchantAnalyticsDataException ex)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.Report.DataInconsistent", ex.Message));
        }
        catch (ArgumentException ex)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.InvalidRequest", ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Result<MerchantAiChatResponse>.Failure(
                new Error("Merchant.AI.AnalyticsUnavailable", ex.Message));
        }
    }
}

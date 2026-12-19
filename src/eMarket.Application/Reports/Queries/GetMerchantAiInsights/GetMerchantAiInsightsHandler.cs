using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Reports.Queries.GetMerchantAiInsights;

internal sealed class GetMerchantAiInsightsHandler(
    ICurrentUser currentUser,
    IBusinessAuthorization businessAuthorization,
    ISellerPlanFeatureService featureService,
    IMerchantAiUsageQuota usageQuota,
    MerchantAiAssistant assistant)
    : IRequestHandler<GetMerchantAiInsightsQuery, Result<MerchantAiInsights>>
{
    public async Task<Result<MerchantAiInsights>> Handle(
        GetMerchantAiInsightsQuery request,
        CancellationToken cancellationToken)
    {
        var businessId = request.BusinessId ?? currentUser.BusinessId?.Value;
        if (businessId is null || businessId == Guid.Empty || !currentUser.IsAuthenticated)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Context.Required", "A seller business context is required."));
        }

        var businessKey = BusinessId.Create(businessId.Value);
        var hasPermission = await businessAuthorization.HasPermissionAsync(
            businessKey,
            Permissions.Business.View,
            cancellationToken);

        if (!hasPermission)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Access.Forbidden", "The user cannot view this business's analytics."));
        }

        var hasProFeature = await featureService.HasFeatureAsync(
            businessId.Value,
            SellerPlanFeatureCodes.AI.MerchantAssistant,
            cancellationToken);
        if (!hasProFeature)
        {
            return Result<MerchantAiInsights>.Failure(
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
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Report.Period.Invalid", "The reporting period is invalid."));
        }

        if (currentUser.UserId is null)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.AI.AuthenticationRequired", "A valid user identity is required."));
        }

        var quotaGranted = await usageQuota.TryAcquireAsync(
            currentUser.UserId.Value,
            limit: 30,
            window: TimeSpan.FromHours(1),
            cancellationToken);

        if (!quotaGranted)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.AI.UsageLimitExceeded", "The merchant AI limit is 30 requests per user per hour."));
        }

        MerchantAiInsights result;
        try
        {
            result = await assistant.CreateInsightsAsync(businessId.Value, request.BranchId, fromUtc, toUtc, cancellationToken);
        }
        catch (MerchantBranchScopeException ex)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Report.InvalidScope", ex.Message));

        }
        catch (MerchantCurrencyAggregationException ex)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Report.CurrencyMismatch", ex.Message));
        }
        catch (MerchantAnalyticsDataException ex)
        {
            return Result<MerchantAiInsights>.Failure(
                new Error("Merchant.Report.DataInconsistent", ex.Message));

        }

        return Result<MerchantAiInsights>.Success(result);
    }
}

using eMarket.Api.Common;
using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;

namespace eMarket.Api.Endpoints.Reports;

public static class GetMerchantSurplusOpportunitiesEndpoint
{
    public static IEndpointRouteBuilder MapGetMerchantSurplusOpportunitiesEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/seller/inventory/surplus-opportunities",
            async (
                Guid businessId,
                Guid? branchId,
                ICurrentUser currentUser,
                IBusinessAuthorization businessAuthorization,
                IMerchantAnalyticsRepository analyticsRepository,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null || !currentUser.IsAuthenticated)
                    return ApiResults.Unauthorized();

                if (businessId == Guid.Empty)
                    return Results.BadRequest(new { Error = "A valid businessId is required." });

                var businessScope = BusinessId.Create(businessId);
                var hasPermission = await businessAuthorization.HasPermissionAsync(
                    businessScope,
                    Permissions.Business.View,
                    cancellationToken);

                if (!hasPermission)
                    return ApiResults.Forbidden();

                var asOfUtc = DateTime.UtcNow;

                try
                {
                    var signals = await analyticsRepository.GetProductSignalsAsync(
                        businessId,
                        branchId,
                        asOfUtc,
                        cancellationToken);

                    var opportunities = MerchantSurplusOpportunityBuilder.Build(signals);

                    return Results.Ok(new
                    {
                        BusinessId = businessId,
                        BranchId = branchId,
                        AsOfUtc = asOfUtc,
                        Method = "30-day observed sales rate; 14-day planning horizon; 30-day minimum stock cover.",
                        IsExpiryAware = false,
                        IsMeasuredWasteReduction = false,
                        Opportunities = opportunities
                    });
                }
                catch (MerchantBranchScopeException)
                {
                    return Results.BadRequest(new
                    {
                        Error = "The selected branch is not available for this business."
                    });
                }
            })
            .RequireAuthorization()
            .WithName("GetMerchantSurplusOpportunities")
            .WithTags("Seller Inventory");

        return app;
    }
}

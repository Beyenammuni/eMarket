using eMarket.Application.Common.Interfaces;
using eMarket.SharedKernel.Constants;
using eMarket.SharedKernel.Results;

namespace eMarket.Api.Common.Authorization;

public static class SellerPlanFeatureEndpointExtensions
{
    public static RouteHandlerBuilder RequireSellerPlanFeature(
        this RouteHandlerBuilder endpoint,
        string featureCode)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(featureCode);

        return endpoint.WithMetadata(new SellerFeatureMetadata(featureCode)).AddEndpointFilter(async (context, next) =>
        {
            var httpContext = context.HttpContext;
            var currentUser = httpContext.RequestServices.GetRequiredService<ICurrentUser>();

            if (currentUser.IsInRole(Roles.Admin) || currentUser.IsInRole(Roles.SuperAdmin))
                return await next(context);

            Guid? businessId = null;
            if (httpContext.Request.RouteValues.TryGetValue("businessId", out var routeValue) &&
                Guid.TryParse(routeValue?.ToString(), out var routeId))
            {
                businessId = routeId;
            }
            else if (Guid.TryParse(
                httpContext.Request.Query["businessId"].FirstOrDefault(),
                out var queryId))
            {
                businessId = queryId;
            }
            else if (Guid.TryParse(
                httpContext.Request.Headers["X-Business-Id"].FirstOrDefault(),
                out var headerId))
            {
                businessId = headerId;
            }
            else
            {
                businessId = currentUser.BusinessId?.Value;
            }

            if (businessId is null || businessId == Guid.Empty)
            {
                return ApiResults.Failure(new Error(
                    "Business.Context.Required",
                    "A business context is required."));
            }

            var featureService = httpContext.RequestServices
                .GetRequiredService<ISellerPlanFeatureService>();

            var hasFeature = await featureService.HasFeatureAsync(
                businessId.Value,
                featureCode,
                httpContext.RequestAborted);

            if (!hasFeature)
            {
                return Results.Json(
                    new
                    {
                        Error = "This feature requires an active Pazora Pro subscription.",
                        RequiredFeature = featureCode
                    },
                    statusCode: StatusCodes.Status402PaymentRequired);
            }

            return await next(context);
        });
    }
}
public sealed record SellerFeatureMetadata(string Feature);

using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;

namespace eMarket.Api.Endpoints.Identity;

public static class CustomerUnifiedDecisionEndpoints
{
    public static IEndpointRouteBuilder MapCustomerUnifiedDecisionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/customer/pazora/decision-plan", async (
            CustomerUnifiedDecisionRequest request,
            ICurrentUser currentUser,
            PazoraUnifiedDecisionService decisionService,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole("Customer") || currentUser.IsInRole("Seller"))
                return Results.Forbid();
            if (request.BusinessId == Guid.Empty || request.BranchId == Guid.Empty ||
                request.Plan is null || request.Plan.Needs is null || request.Plan.Needs.Count == 0)
                return Results.BadRequest(new { Error = "Business, branch and at least one household product need are required." });

            try
            {
                var result = await decisionService.PlanAsync(
                    request.BusinessId, request.BranchId, request.Plan, ct);
                return Results.Ok(new
                {
                    RecommendationOnly = true,
                    CheckoutReservationCreated = false,
                    Message = "This is a planning recommendation. It does not reserve stock or create an order.",
                    Decision = result
                });
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }
        })
        .RequireAuthorization(policy =>
            policy.RequireAssertion(context =>
                context.User.IsInRole("Customer") &&
                !context.User.IsInRole("Seller")))
        .WithName("CreateCustomerUnifiedDecisionPlan")
        .WithTags("Pazora Decision Engine");

        return app;
    }
}

public sealed record CustomerUnifiedDecisionRequest(
    Guid BusinessId,
    Guid BranchId,
    HouseholdDecisionPlanRequest Plan);

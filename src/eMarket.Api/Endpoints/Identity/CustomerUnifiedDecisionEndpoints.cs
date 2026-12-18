using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Identity;

public static class CustomerUnifiedDecisionEndpoints
{
    public static IEndpointRouteBuilder MapCustomerUnifiedDecisionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/customer/pazora/decision-branches", async (
            ICurrentUser currentUser, IBusinessDbContext db, CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole("Customer") || currentUser.IsInRole("Seller"))
                return Results.Forbid();

            var branches = await (
                from branch in db.Branches.AsNoTracking()
                join business in db.Businesses.AsNoTracking()
                    on branch.BusinessId equals business.Id
                where branch.IsActive && business.IsApproved &&
                    business.Status == BusinessStatus.Active
                orderby business.Name.Value, branch.Name
                select new
                {
                    BranchId = branch.Id.Value,
                    BusinessId = business.Id.Value,
                    BusinessName = business.Name.Value,
                    BranchName = branch.Name,
                    branch.City,
                    branch.District
                }).ToListAsync(ct);

            return Results.Ok(branches);
        })
        .RequireAuthorization(policy =>
            policy.RequireAssertion(context =>
                context.User.IsInRole("Customer") &&
                !context.User.IsInRole("Seller")))
        .WithName("GetCustomerDecisionBranches")
        .WithTags("Pazora Decision Engine");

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
            if (request.BranchIds is null || request.BranchIds.Count == 0 ||
                request.Plan is null || request.Plan.Needs is null || request.Plan.Needs.Count == 0)
                return Results.BadRequest(new { Error = "At least one branch and one household product need are required." });

            try
            {
                var result = await decisionService.PlanAsync(
                    request.BranchIds, request.Plan, ct);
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
    IReadOnlyCollection<Guid> BranchIds,
    HouseholdDecisionPlanRequest Plan);

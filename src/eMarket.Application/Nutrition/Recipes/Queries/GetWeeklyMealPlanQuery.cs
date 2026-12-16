using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using MediatR;
namespace eMarket.Application.Nutrition.Recipes.Queries;
public sealed record GetWeeklyMealPlanQuery(Guid PlanId) : IRequest<Result<WeeklyMealPlan>>;
internal sealed class GetWeeklyMealPlanHandler(ICurrentUser user, IRecipeRepository recipes) : IRequestHandler<GetWeeklyMealPlanQuery, Result<WeeklyMealPlan>>
{
    public async Task<Result<WeeklyMealPlan>> Handle(GetWeeklyMealPlanQuery q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.User.Required", "Customer authentication is required."));
        var plan = await recipes.GetPlanAsync(q.PlanId, user.UserId.Value, ct);
        return plan is null ? Result<WeeklyMealPlan>.Failure(new Error("MealPlan.NotFound", "Meal plan not found.")) : Result<WeeklyMealPlan>.Success(plan);
    }
}

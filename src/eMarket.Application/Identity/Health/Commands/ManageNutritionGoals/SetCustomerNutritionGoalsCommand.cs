using eMarket.Domain.Identity.Health;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Commands.ManageNutritionGoals;

public sealed record SetCustomerNutritionGoalsCommand(
    IReadOnlyCollection<NutritionGoal> Goals)
    : IRequest<Result<bool>>;

using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.VerifyProductNutrition;

public sealed record VerifyProductNutritionCommand(Guid ProductId)
    : IRequest<Result<bool>>;

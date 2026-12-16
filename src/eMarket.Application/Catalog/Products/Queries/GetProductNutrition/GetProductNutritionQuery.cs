using eMarket.Application.Catalog.Products.Queries.GetProductById;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetProductNutrition;

public sealed record GetProductNutritionQuery(Guid ProductId)
    : IRequest<Result<NutritionProfileResponse>>;

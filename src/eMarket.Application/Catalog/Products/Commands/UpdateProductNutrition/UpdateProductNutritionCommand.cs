using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.UpdateProductNutrition;

public sealed record UpdateProductNutritionCommand(
    Guid ProductId,
    NutritionMeasurementBasis MeasurementBasis,
    decimal? EnergyKcal,
    decimal? Protein,
    decimal? Carbohydrates,
    decimal? Sugars,
    decimal? AddedSugars,
    decimal? Fat,
    decimal? SaturatedFat,
    decimal? TransFat,
    decimal? Fiber,
    decimal? Salt,
    decimal? SodiumMg,
    decimal? PotassiumMg,
    decimal? PhosphorusMg,
    decimal? CholesterolMg,
    string? Ingredients)
    : IRequest<Result<bool>>;

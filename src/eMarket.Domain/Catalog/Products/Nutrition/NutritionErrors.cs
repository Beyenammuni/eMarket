using eMarket.SharedKernel.Results;

namespace eMarket.Domain.Catalog.Products.Nutrition;

public static class NutritionErrors
{
    public static readonly Error MeasurementBasisRequired = new(
        "Nutrition.MeasurementBasis.Required",
        "Measurement basis is required when applying nutrition filters.");

    public static readonly Error InvalidMeasurementBasis = new(
        "Nutrition.MeasurementBasis.Invalid",
        "The selected nutrition measurement basis is invalid.");
}

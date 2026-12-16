
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Common.Interfaces.Nutrition;

public interface INutritionDataProvider
{
    string ProviderName { get; }

    Task<NutritionDataResult?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

}

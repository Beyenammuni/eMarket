using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.SharedKernel.Results;

namespace eMarket.Application.Nutrition.Services;

public sealed class NutritionProductSearchService(
    IProductRepository productRepository)
{
    public async Task<Result<NutritionProductSearchResponse>> SearchAsync(
        NutritionProductSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var hasNutritionFilters =
            criteria.MinProtein is not null ||
            criteria.MaxSugar is not null ||
            criteria.MaxSalt is not null;

        if (hasNutritionFilters && criteria.MeasurementBasis is null)
        {
            return Result<NutritionProductSearchResponse>.Failure(
                NutritionErrors.MeasurementBasisRequired);
        }

        if (criteria.MeasurementBasis is not null &&
            !Enum.IsDefined(criteria.MeasurementBasis.Value))
        {
            return Result<NutritionProductSearchResponse>.Failure(
                NutritionErrors.InvalidMeasurementBasis);
        }

        var (products, totalCount) =
            await productRepository.SearchNutritionProductsAsync(
                criteria,
                cancellationToken);
        var stockAvailability = await productRepository.GetStockAvailabilityAsync(
            products.Select(product => product.Id).ToArray(),
            cancellationToken: cancellationToken);
        var stockByProduct = stockAvailability
            .Where(item => item.VariantId is null)
            .ToDictionary(item => item.ProductId, item => item.AvailableQuantity);

        var results = products
            .Select(product =>
            {
                var nutrition = product.NutritionProfile;

                return new NutritionProductSearchResult(
                    ProductId: product.Id.Value,
                    BusinessId: product.BusinessId.Value,
                    Name: product.Name.ToString(),
                    Price: product.Price.Amount,
                    StockQuantity: stockByProduct.GetValueOrDefault(product.Id.Value),
                    HasNutritionData: nutrition is not null,
                    DataSource: nutrition?.DataSource,
                    IsNutritionDataVerified: nutrition?.IsVerified ?? false,
                    EnergyKcal: nutrition?.EnergyKcal,
                    Protein: nutrition?.Protein,
                    Carbohydrates: nutrition?.Carbohydrates,
                    Sugars: nutrition?.Sugars,
                    AddedSugars: nutrition?.AddedSugars,
                    Fat: nutrition?.Fat,
                    SaturatedFat: nutrition?.SaturatedFat,
                    Fiber: nutrition?.Fiber,
                    Salt: nutrition?.Salt,
                    MeasurementBasis: nutrition?.MeasurementBasis.ToString(),
                    ProductCategory: nutrition?.ProductCategory.ToString(),
                    Allergens: product.Allergens
                        .Select(x => $"{x.Allergen}:{x.Presence}")
                        .ToArray(),
                    DietaryClassifications: product.DietaryClassifications
                        .Select(x => $"{x.Type}:{x.Status}")
                        .ToArray(),
                    ImageUrl: product.ImageUrl,
                    Currency: product.Price.Currency.ToString());
            })
            .ToList();

        return Result<NutritionProductSearchResponse>.Success(
            new NutritionProductSearchResponse(
                results,
                totalCount,
                Math.Max(criteria.Page, 1),
                Math.Clamp(criteria.PageSize, 1, 100)));
    }
}
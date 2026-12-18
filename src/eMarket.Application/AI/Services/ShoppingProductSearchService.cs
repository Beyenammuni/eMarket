
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.AI.Shopping.Services;

public sealed class ShoppingProductSearchService(
    IProductRepository productRepository)
{
    public async Task<ShoppingProductSearchResult> SearchAsync(
        ShoppingProductSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var (products, totalCount) =
            await productRepository.SearchShoppingProductsAsync(
                criteria,
                cancellationToken);

        var items = products
            .Select(product => new ShoppingProductItem(
                ProductId: product.Id.Value,
                Name: product.Name.Value,
                Description: product.Description.Value,
                Sku: product.Sku.Value,
                Price: product.Price.Amount,
                Currency: product.Price.Currency,
                ImageUrl: product.ImageUrl,
                StockQuantity: product.StockQuantity,
                BusinessId: product.BusinessId.Value,
                CategoryId: product.CategoryId.Value,
                Nutrition: product.NutritionProfile is null ? null : new ShoppingProductNutrition(
                    product.NutritionProfile.IsVerified,
                    product.NutritionProfile.MeasurementBasis,
                    product.NutritionProfile.EnergyKcal,
                    product.NutritionProfile.Protein,
                    product.NutritionProfile.AddedSugars,
                    product.NutritionProfile.Fiber,
                    product.NutritionProfile.SodiumMg),
                Package: product.Package is null ? null : new ShoppingProductPackage(
                    product.Package.NetAmount,
                    product.Package.Unit,
                    product.Package.UnitsPerPackage,
                    product.Package.EdibleFraction),
                AllergenInformationStatus: product.AllergenInformationStatus.ToString(),
                Allergens: product.Allergens.Select(x => new ShoppingProductAllergen(
                    x.Allergen.ToString(), x.Presence.ToString())).ToArray(),
                DietaryClassifications: product.DietaryClassifications.Select(x =>
                    new ShoppingProductDietaryClassification(x.Type.ToString(), x.Status.ToString())).ToArray()))
            .ToList();

        return new ShoppingProductSearchResult(
            Products: items,
            TotalCount: totalCount,
            Page: Math.Max(criteria.Page, 1),
            PageSize: Math.Clamp(criteria.PageSize, 1, 100));
    }
}

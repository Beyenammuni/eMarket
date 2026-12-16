using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Nutrition;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Mapping;
using eMarket.Domain.Catalog.Products;
using Microsoft.Extensions.Logging;

namespace eMarket.Application.Nutrition.Services;

public sealed class NutritionDataImportService(
    INutritionDataProvider dataProvider,
    IProductRepository productRepository,
    ICatalogDbContext catalogDbContext,
    ICurrentUser currentUser,
    ILogger<NutritionDataImportService> logger)
{
    public async Task<bool> ImportByBarcodeAsync(
    Guid productId,
    string barcode,
    CancellationToken cancellationToken = default)
    {
        if (currentUser.BusinessId is null)
            throw new UnauthorizedAccessException(
                "A business context is required.");

        var id = ProductId.Create(productId);

        var product = await productRepository.GetByIdAsync(
            id,
            currentUser.BusinessId,
            cancellationToken);

        if (product is null)
        {
            logger.LogWarning(
                "Nutrition import failed: Product {ProductId} was not found for Business {BusinessId}.",
                productId,
                currentUser.BusinessId);

            return false;
        }

        var data = await dataProvider.FindByBarcodeAsync(
            barcode,
            cancellationToken);

        if (data is null)
        {
            logger.LogWarning(
                "Nutrition import failed: Barcode {Barcode} was not found in {Provider}.",
                barcode,
                dataProvider.ProviderName);

            return false;
        }

        // 1. Import nutrition values.
        var mappedProfile = NutritionDataMapper.Map(id, data);
        var nutritionImported = false;

        if (mappedProfile is not null)
        {
            if (product.NutritionProfile is null)
            {
                product.SetNutritionProfile(mappedProfile);
                nutritionImported = true;
            }
            else if (!product.NutritionProfile.HasManualOverrides)
            {
                product.NutritionProfile.Update(
                    mappedProfile.MeasurementBasis,
                    productCategory: mappedProfile.ProductCategory,
                    mappedProfile.EnergyKcal,
                    mappedProfile.Protein,
                    mappedProfile.Carbohydrates,
                    mappedProfile.Sugars,
                    mappedProfile.AddedSugars,
                    mappedProfile.Fat,
                    mappedProfile.SaturatedFat,
                    mappedProfile.TransFat,
                    mappedProfile.Fiber,
                    mappedProfile.Salt,
                    mappedProfile.SodiumMg,
                    mappedProfile.PotassiumMg,
                    mappedProfile.PhosphorusMg,
                    mappedProfile.CholesterolMg,
                    mappedProfile.Ingredients,
                    mappedProfile.DataSource,
                    mappedProfile.FruitVegetableLegumePercentage,
                    mappedProfile.ContainsNonNutritiveSweeteners,
                    mappedProfile.IsWater);

                product.NutritionProfile.SetImportProvenance(
                    data.Barcode,
                    data.SourceUrl,
                    data.RetrievedAtUtc);

                nutritionImported = true;
            }
            else
            {
                logger.LogInformation(
                    "Nutrition profile import skipped because Product {ProductId} has manual overrides.",
                    productId);
            }
        }

        // 2. Import dietary classifications independently.
        var classifications = DietaryClassificationMapper.Map(id, data);

        if (classifications.Count > 0)
        {
            product.UpdateDietaryClassifications(classifications);
        }

        var allergens = AllergenDataMapper.Map(id, data);
        foreach (var allergen in allergens)
            product.AddAllergen(allergen);

        // 3. Save if at least one type of data was imported.
        if (!nutritionImported && classifications.Count == 0 && allergens.Count == 0)
        {
            logger.LogWarning(
                "Nutrition import failed: No usable nutrition or dietary classification data for barcode {Barcode}.",
                barcode);

            return false;
        }

        await catalogDbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Nutrition data imported for Product {ProductId}. NutritionProfile: {HasNutritionProfile}, DietaryClassifications: {ClassificationCount}, AllergenRecords: {AllergenCount}.",
            productId,
            nutritionImported,
            classifications.Count,
            allergens.Count);

        return true;
    }
}

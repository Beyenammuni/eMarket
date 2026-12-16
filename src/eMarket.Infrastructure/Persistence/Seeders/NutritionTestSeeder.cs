
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using Microsoft.Extensions.Logging;

namespace eMarket.Infrastructure.Persistence.Seeders;

public sealed class NutritionTestSeeder(
    IProductRepository productRepository,
    IUnitOfWork unitOfWork,
    ILogger<NutritionTestSeeder> logger)
{
    private static readonly Guid TestProductId =
        Guid.Parse("089D10E0-2C61-49A2-A9F9-90E9B08D9D4F");

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        var product = await productRepository.GetByIdAsync(
            ProductId.Create(TestProductId),
            cancellationToken);

        if (product is null)
        {
            logger.LogWarning(
                "Nutrition test product was not found.");

            return;
        }

        if (product.NutritionProfile is not null)
        {
            logger.LogInformation(
                "Nutrition test profile already exists.");

            return;
        }

        var profile = ProductNutritionProfile.Create(
            productId: product.Id,
            measurementBasis: NutritionMeasurementBasis.Per100Grams,
            productCategory: NutritionProductCategory.GeneralFood,
            energyKcal: null,
            protein: null,
            carbohydrates: null,
            sugars: null,
            addedSugars: null,
            fat: null,
            saturatedFat: null,
            transFat: null,
            fiber: null,
            salt: null,
            sodiumMg: null,
            potassiumMg: null,
            phosphorusMg: null,
            cholesterolMg: null,
            ingredients: null,
            dataSource: "Development Test Data - Not Verified",
            fruitVegetableLegumePercentage: null,
            containsNonNutritiveSweeteners: null);

        var result = product.SetNutritionProfile(profile);

        if (result.IsFailure)
        {
            logger.LogWarning(
                "Could not attach nutrition test profile.");

            return;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Nutrition test profile created. Verified: false.");
    }
}

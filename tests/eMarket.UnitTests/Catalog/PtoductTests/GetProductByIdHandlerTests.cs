
using eMarket.Application.Catalog.Products.Queries.GetProductById;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Promotions.Entities;
using eMarket.SharedKernel.Results;
using FluentAssertions;
using Moq;
using System.Timers;

namespace eMarket.UnitTests.Catalog.Products;

public sealed class GetProductByIdHandlerTests
{
    private readonly Mock<IProductRepository> _productRepository = new();
    private readonly Mock<IPromotionRepository> _promotionRepository = new();

    private GetProductByIdHandler CreateHandler()
    {
        return new GetProductByIdHandler(
            _productRepository.Object,
            _promotionRepository.Object);
    }

    private void SetupNoPromotions(Product product)
    {
        _promotionRepository
            .Setup(x => x.GetActiveForProductAsync(
                product.BusinessId,
                product.Id,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Promotion>());
    }

    private static Product CreateProduct()
    {
        return Product.Create(
            BusinessId.New(),
            CategoryId.New(),
            ProductName.Create("Milk"),
            ProductDescription.Create("Fresh milk"),
            Money.Create(10m, Currency.USD),
            Sku.Create("MILK-001"))
            .Value;
    }

    private void SetupProduct(Product product)
    {
        _productRepository
            .Setup(x => x.GetByIdAsync(
                It.IsAny<ProductId>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);

        _productRepository
            .Setup(x => x.GetStockAvailabilityAsync(
                It.IsAny<IReadOnlyCollection<ProductId>>(),
                It.IsAny<Guid?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ProductStockAvailability>());

        SetupNoPromotions(product);
    }

    [Fact]
    public async Task Handle_Should_Return_NotFound_When_Product_Does_Not_Exist()
    {
        // Arrange
        _productRepository
            .Setup(x => x.GetByIdAsync(
                It.IsAny<ProductId>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(Guid.NewGuid()),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();

        _promotionRepository.Verify(
            x => x.GetActiveForProductAsync(
                It.IsAny<BusinessId>(),
                It.IsAny<ProductId>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_Should_Return_Product_With_Nutrition_Profile()
    {
        // Arrange
        var product = CreateProduct();

        var nutrition = ProductNutritionProfile.Create(
            product.Id,
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.Cheese,
            250m,
            10m,
            30m,
            5m,
            2m,
            8m,
            3m,
            0m,
            4m,
            1m,
            400m,
            150m,
            100m,
            20m,
            "Milk",
            "Official source",
            35,
            true);


        product.SetNutritionProfile(nutrition);
        nutrition.Verify(Guid.NewGuid());

        SetupProduct(product);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(product.Id.Value),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();

        result.Value.Nutrition.Should().NotBeNull();
        result.Value.Nutrition!.EnergyKcal.Should().Be(250m);
        result.Value.Nutrition.Protein.Should().Be(10m);
        result.Value.Nutrition.Carbohydrates.Should().Be(30m);
        result.Value.Nutrition.Fat.Should().Be(8m);
        result.Value.Nutrition.IsVerified.Should().BeTrue();
        result.Value.Nutrition.DataSource.Should().Be("Official source");
        result.Value.Nutrition.LastVerifiedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_Should_Return_Null_Nutrition_When_Profile_Does_Not_Exist()
    {
        // Arrange
        var product = CreateProduct();

        SetupProduct(product);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(product.Id.Value),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Nutrition.Should().BeNull();
    }

    [Fact]
    public async Task Handle_Should_Preserve_Unknown_Nutritional_Values_As_Null()
    {
        // Arrange
        var product = CreateProduct();

        var nutrition = ProductNutritionProfile.Create(
            product.Id,
            NutritionMeasurementBasis.Per100Grams,
            NutritionProductCategory.Other,
            100m,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "Source",
            null,
            null);

        product.SetNutritionProfile(nutrition);
        nutrition.Verify(Guid.NewGuid());
        SetupProduct(product);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(product.Id.Value),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Nutrition!.EnergyKcal.Should().Be(100m);
        result.Value.Nutrition.Protein.Should().BeNull();
        result.Value.Nutrition.Fat.Should().BeNull();
        result.Value.Nutrition.Salt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_Should_Return_Allergens_And_Assessment_Status()
    {
        // Arrange
        var product = CreateProduct();

        product.AddAllergen(
            ProductAllergen.Create(
                product.Id,
                AllergenType.Milk,
                AllergenPresence.Contains));

        product.AddAllergen(
            ProductAllergen.Create(
                product.Id,
                AllergenType.Soybeans,
                AllergenPresence.MayContain));

        product.UpdateAllergenInformationStatus(
            AllergenInformationStatus.Complete);

        SetupProduct(product);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(product.Id.Value),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();

        result.Value.Allergens.Should().HaveCount(2);

        result.Value.Allergens.Should().Contain(x =>
            x.Allergen == AllergenType.Milk &&
            x.Presence == AllergenPresence.Contains);

        result.Value.Allergens.Should().Contain(x =>
            x.Allergen == AllergenType.Soybeans &&
            x.Presence == AllergenPresence.MayContain);

        result.Value.AllergenInformationStatus.Should()
            .Be(AllergenInformationStatus.Complete);
    }

    [Fact]
    public async Task Handle_Should_Preserve_Unknown_Allergen_Status_When_No_Assessment_Exists()
    {
        // Arrange
        var product = CreateProduct();

        SetupProduct(product);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(
            new GetProductByIdQuery(product.Id.Value),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Allergens.Should().BeEmpty();

        result.Value.AllergenInformationStatus.Should()
            .Be(AllergenInformationStatus.Unknown);
    }
}

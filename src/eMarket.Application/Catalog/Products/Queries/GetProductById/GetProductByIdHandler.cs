
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Catalog.Products.Queries.GetProducts;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Promotions.Entities;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetProductById;

internal sealed class GetProductByIdHandler
    : IRequestHandler<GetProductByIdQuery, Result<GetProductByIdResponse>>
{
    private readonly IProductRepository _repository;
    private readonly IPromotionRepository _promotionRepository;

    public GetProductByIdHandler(
        IProductRepository repository,
        IPromotionRepository promotionRepository)
    {
        _repository = repository;
        _promotionRepository = promotionRepository;
    }

    public async Task<Result<GetProductByIdResponse>> Handle(
        GetProductByIdQuery request,
        CancellationToken cancellationToken)
    {
        var product = await _repository.GetByIdAsync(
            ProductId.Create(request.Id),
            cancellationToken);

        if (product is null || product.IsDeleted)
        {
            return Result<GetProductByIdResponse>
                .Failure(ProductErrors.NotFound);
        }

        var stockAvailability = await _repository.GetStockAvailabilityAsync(
            [product.Id],
            cancellationToken: cancellationToken);
        var stockByKey = stockAvailability.ToDictionary(
            item => item.VariantId ?? Guid.Empty,
            item => item.AvailableQuantity);

        var promotions = await _promotionRepository.GetActiveForProductAsync(
            product.BusinessId,
            product.Id,
            DateTime.UtcNow,
            cancellationToken);

        var promotionData = promotions
            .SelectMany(promotion =>
                promotion.Items
                    .Where(item => item.ProductId.Value == product.Id.Value)
                    .Select(item => (Promotion: promotion, Item: item)))
            .FirstOrDefault();

        PromotionPriceDto? productPromotion = null;

        if (promotionData.Promotion is not null &&
            promotionData.Item is not null)
        {
            productPromotion = CreatePromotionPrice(
                product.Price,
                promotionData.Promotion,
                promotionData.Item);
        }

        var variants = product.Variants
            .Select(variant =>
            {
                PromotionPriceDto? variantPromotion = null;

                if (promotionData.Promotion is not null &&
                    promotionData.Item is not null)
                {
                    var originalPrice = Money.Create(
                        variant.Price,
                        product.Price.Currency);

                    variantPromotion = CreatePromotionPrice(
                        originalPrice,
                        promotionData.Promotion,
                        promotionData.Item);
                }

                return new ProductVariantResponse(
                    variant.Id,
                    variant.Name,
                    variant.Sku,
                    variant.Price,
                    stockByKey.GetValueOrDefault(variant.Id),
                    variant.IsActive,
                    variantPromotion);
            })
            .ToList();

        var nutrition = product.NutritionProfile is { IsVerified: true } profile
    ? new NutritionProfileResponse(
        profile.MeasurementBasis,
        profile.EnergyKcal,
        profile.Protein,
        profile.Carbohydrates,
        profile.Sugars,
        profile.AddedSugars,
        profile.Fat,
        profile.SaturatedFat,
        profile.TransFat,
        profile.Fiber,
        profile.Salt,
        profile.SodiumMg,
        profile.PotassiumMg,
        profile.PhosphorusMg,
        profile.CholesterolMg,
        profile.Ingredients,
        profile.DataSource,
        profile.IsVerified,
        profile.LastVerifiedAt)
    : null;
        var allergens = product.Allergens
            .Select(x => new ProductAllergenResponse(
                x.Allergen,
                x.Presence))
            .ToList();

        var images = product.Images
            .OrderBy(image => image.DisplayOrder)
            .Select(image => new ProductImageResponse(
                image.Id,
                image.ImageUrl,
                image.AltText,
                image.DisplayOrder,
                image.IsPrimary))
            .ToList();

        if (images.Count == 0 && !string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            images.Add(new ProductImageResponse(
                Guid.Empty,
                product.ImageUrl,
                product.Name.Value,
                0,
                true));
        }

        return Result<GetProductByIdResponse>.Success(
            new GetProductByIdResponse(
                product.Id.Value,
                product.BusinessId.Value,
                product.CategoryId.Value,
                product.Name.Value,
                product.Description.Value,
                product.Price.Amount,
                product.Sku.Value,
                product.ImageUrl,
                stockByKey.GetValueOrDefault(Guid.Empty),
                product.Status.ToString(),
                product.CreatedAt,
                variants,
                                product.OptionGroups
                    .Select(group => new ProductOptionGroupResponse(
                        group.Id,
                        group.Name,
                        group.IsRequired,
                        group.MinSelections,
                        group.MaxSelections,
                        group.DisplayOrder,
                        group.IsActive,
                        group.Options
                            .Select(option => new ProductOptionResponse(
                                option.Id,
                                option.Name,
                                option.AdditionalPrice,
                                option.IsActive,
                                option.DisplayOrder))
                            .ToList()))
                    .ToList(),
                nutrition,
                allergens,
                product.AllergenInformationStatus,
                productPromotion,
                images));
    }

    private static PromotionPriceDto? CreatePromotionPrice(
        Money originalPrice,
        Promotion promotion,
        PromotionItem promotionItem)
    {
        try
        {
            var discountedPrice =
                promotionItem.CalculateDiscountedPrice(originalPrice);

            return new PromotionPriceDto(
                originalPrice.Amount,
                discountedPrice.Amount,
                promotionItem.DiscountType,
                promotionItem.DiscountValue,
                promotion.Name);
        }
        catch (InvalidOperationException)
        {
            // The fixed discount is not valid for this price.
            return null;
        }
    }
}

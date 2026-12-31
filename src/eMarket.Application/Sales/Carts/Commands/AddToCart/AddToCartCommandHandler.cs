using eMarket.Application.Common.Interfaces;
using eMarket.Application.Sales.Carts;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Carts;
using eMarket.Domain.Sales.Carts.ValueObjects;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Carts.Commands.AddToCart;

internal sealed class AddToCartCommandHandler
    : IRequestHandler<AddToCartCommand, Result>
{
    private readonly IProductRepository _productRepository;
    private readonly ICartRepository _cartRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IPromotionPricingService _promotionPricingService;
    public AddToCartCommandHandler(
        IProductRepository productRepository,
        ICartRepository cartRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IPromotionPricingService promotionPricingService)
    {
        _productRepository = productRepository;
        _cartRepository = cartRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _promotionPricingService = promotionPricingService;
    }


    public async Task<Result> Handle(
        AddToCartCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (userId is null)
            return Result.Failure(CartErrors.Unauthorized);

        var product = await _productRepository.GetByIdAsync(
            ProductId.Create(request.ProductId),
            cancellationToken);

        if (product is null)
            return Result.Failure(ProductErrors.NotFound);

        if (product.Status != ProductStatus.Active || product.IsDeleted)
            return Result.Failure(ProductErrors.ProductNotAvailable);

        if (!ProductOptionSelection.TryCreate(
            product,
            request.SelectedOptionIds,
            out var selectedOptionsJson,
            out var optionsAdditionalPrice))
        {
            return Result.Failure(new Error(
                "Cart.InvalidProductOptions",
                "Selected product options are invalid or do not satisfy the required selection rules."));
        }

        var unitPrice = product.Price;
        var availableStock = 0;
        Guid? variantId = null;
        string? variantName = null;

        if (request.VariantId.HasValue)
        {
            var variant = product.Variants.FirstOrDefault(
                x => x.Id == request.VariantId.Value);

            if (variant is null || !variant.IsActive)
                return Result.Failure(ProductErrors.NotFound);

            variantId = variant.Id;
            variantName = variant.Name;
            unitPrice = Money.Create(variant.Price, product.Price.Currency);
            availableStock = 0;
        }
        var stockAvailability = await _productRepository.GetStockAvailabilityAsync(
            [product.Id], cancellationToken: cancellationToken);
        availableStock = stockAvailability
            .Where(item => item.VariantId == variantId)
            .Select(item => item.AvailableQuantity)
            .FirstOrDefault();

        var cart = await _cartRepository.GetActiveByUserAsync(
            userId,
            cancellationToken);

        if (cart is null)
        {
            var cartResult = Cart.Create(userId);

            if (cartResult.IsFailure)
                return Result.Failure(cartResult.Error);

            cart = cartResult.Value!;

            await _cartRepository.AddAsync(cart, cancellationToken);
        }
        var pricing = await _promotionPricingService.CalculateAsync(
    product.BusinessId,
    product.Id,
    unitPrice,
    cancellationToken);

        unitPrice = Money.Create(
            pricing.FinalUnitPrice.Amount + optionsAdditionalPrice,
            pricing.FinalUnitPrice.Currency);

        var quantityInOtherOptionLines = cart.Items
            .Where(x =>
                x.ProductId == product.Id &&
                x.VariantId == variantId &&
                !string.Equals(
                    x.SelectedOptionsJson,
                    selectedOptionsJson,
                    StringComparison.Ordinal))
            .Sum(x => x.Quantity.Value);

        var stockAvailableForSelection = Math.Max(
            0,
            availableStock - quantityInOtherOptionLines);

        var result = cart.AddItem(
            product.Id,
            variantId,
            variantName,
            unitPrice,
            Quantity.Create(request.Quantity),
            stockAvailableForSelection,
            selectedOptionsJson);

        if (result.IsFailure)
            return result;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

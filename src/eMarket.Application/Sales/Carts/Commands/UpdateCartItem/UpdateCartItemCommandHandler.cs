using eMarket.Application.Common.Interfaces;
using eMarket.Application.Sales.Carts;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Sales.Carts;
using eMarket.Domain.Sales.Carts.ValueObjects;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Carts.Commands.UpdateCartItem;

internal sealed class UpdateCartItemCommandHandler
    : IRequestHandler<UpdateCartItemCommand, Result>
{
    private readonly ICartRepository _cartRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IPromotionPricingService _promotionPricingService;

    public UpdateCartItemCommandHandler(
        ICartRepository cartRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IPromotionPricingService promotionPricingService)
    {
        _cartRepository = cartRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _promotionPricingService = promotionPricingService;
    }

    public async Task<Result> Handle(UpdateCartItemCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null)
            return Result.Failure(CartErrors.Unauthorized);

        var cart = await _cartRepository.GetActiveByUserAsync(userId, cancellationToken);
        if (cart is null)
            return Result.Failure(CartErrors.EmptyCart);

        var cartItem = cart.Items.FirstOrDefault(x => x.Id == request.CartItemId);
        if (cartItem is null)
            return Result.Failure(CartErrors.ProductNotFound);

        var product = await _productRepository.GetByIdAsync(cartItem.ProductId, cancellationToken);
        if (product is null)
            return Result.Failure(ProductErrors.NotFound);
        if (product.Status != ProductStatus.Active || product.IsDeleted)
            return Result.Failure(ProductErrors.ProductNotAvailable);

        var variant = cartItem.VariantId.HasValue
            ? product.Variants.FirstOrDefault(x => x.Id == cartItem.VariantId.Value && x.IsActive)
            : null;
        if (cartItem.VariantId.HasValue && variant is null)
            return Result.Failure(ProductErrors.NotFound);

        var availableStock = variant?.StockQuantity ?? product.StockQuantity;
        if (request.Quantity <= 0)
            return Result.Failure(CartErrors.InvalidQuantity);

        var quantityInOtherOptionLines = cart.Items
            .Where(x =>
                x.Id != cartItem.Id &&
                x.ProductId == cartItem.ProductId &&
                x.VariantId == cartItem.VariantId)
            .Sum(x => x.Quantity.Value);

        var stockAvailableForLine = Math.Max(0, availableStock - quantityInOtherOptionLines);
        if (request.Quantity > stockAvailableForLine)
            return Result.Failure(CartErrors.InsufficientStock);

        var optionsAdditionalPrice =
            ProductOptionSelection.GetSnapshotAdditionalPrice(cartItem.SelectedOptionsJson);

        var basePrice = variant is not null
            ? Money.Create(variant.Price, product.Price.Currency)
            : product.Price;
        {
            return Result.Failure(
                ProductErrors.ProductNotAvailable);
        }
        var availableStock = product.StockQuantity;

        if (request.VariantId is not null)
        {
            var variant = product.Variants.FirstOrDefault(
                x => x.Id == request.VariantId.Value &&
                     x.IsActive);

            if (variant is null)
            {
                return Result.Failure(
                    ProductErrors.NotFound);
            }

            availableStock = variant.StockQuantity;
        }

        if (request.Quantity > availableStock)
        {
            return Result.Failure(
                CartErrors.InsufficientStock);
        }
        var cartItem = cart.Items.FirstOrDefault(x =>
            x.ProductId == ProductId.Create(request.ProductId) &&
            x.VariantId == request.VariantId);
        if (cartItem is null)
            return Result.Failure(CartErrors.ProductNotFound);

        if (!ProductOptionSelection.AreStillValid(
            product,
            cartItem.SelectedOptionsJson,
            out var optionsAdditionalPrice))
        {
            return Result.Failure(new Error(
                "Cart.ProductOptionsChanged",
                "Selected product options are no longer available. Remove this item and select the options again."));
        }

        var originalUnitPrice = request.VariantId.HasValue
    ? Money.Create(
        product.Variants.First(x => x.Id == request.VariantId.Value).Price,
        product.Price.Currency)
    : product.Price;

        var pricing = await _promotionPricingService.CalculateAsync(
            product.BusinessId, product.Id, basePrice, cancellationToken);
        var finalPriceWithOptions = Money.Create(
            pricing.FinalUnitPrice.Amount + optionsAdditionalPrice,
            pricing.FinalUnitPrice.Currency);

        var finalPriceWithOptions = Money.Create(
            pricing.FinalUnitPrice.Amount + optionsAdditionalPrice,
            pricing.FinalUnitPrice.Currency);

        var result = cart.ChangeItemQuantity(
            cartItem.Id, Quantity.Create(request.Quantity), finalPriceWithOptions);
          product.Id,
          Quantity.Create(request.Quantity),
          finalPriceWithOptions,
          request.VariantId);

        if (result.IsFailure)
            return result;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
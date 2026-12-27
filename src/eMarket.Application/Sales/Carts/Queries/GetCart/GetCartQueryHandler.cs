using eMarket.Application.Common.Interfaces;
using eMarket.Application.Sales.Carts;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Sales.Carts;
using eMarket.Domain.Sales.Carts.ValueObjects;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Carts.Queries.GetCart;

internal sealed class GetCartQueryHandler
    : IRequestHandler<GetCartQuery, Result<GetCartResponse>>
{
    private readonly ICartRepository _cartRepository;
    private readonly ICurrentUser _currentUser;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPromotionPricingService _promotionPricingService;

    public GetCartQueryHandler(
        ICartRepository cartRepository,
        ICurrentUser currentUser,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IPromotionPricingService promotionPricingService)
    {
        _cartRepository = cartRepository;
        _currentUser = currentUser;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _promotionPricingService = promotionPricingService;
    }

    public async Task<Result<GetCartResponse>> Handle(
        GetCartQuery request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null)
            return Result<GetCartResponse>.Failure(CartErrors.Unauthorized);

        var cart = await _cartRepository.GetActiveByUserAsync(userId, cancellationToken);
        if (cart is null)
            return Result<GetCartResponse>.Failure(CartErrors.EmptyCart);

        var changed = false;
        var allocatedCartStock = new Dictionary<(Guid ProductId, Guid? VariantId), int>();
        var stockLimitByCartItemId = new Dictionary<Guid, int>();
        foreach (var item in cart.Items.ToList())
        {
            var product = await _productRepository.GetByIdAsync(item.ProductId, cancellationToken);
            if (product is null || product.Status != ProductStatus.Active || product.IsDeleted)
            {
                cart.RemoveItem(item.Id);
                changed = true;
                continue;
            }

            var availableStock = product.StockQuantity;
            var variant = item.VariantId.HasValue
                ? product.Variants.FirstOrDefault(x => x.Id == item.VariantId.Value && x.IsActive)
                : null;

            if (item.VariantId.HasValue && variant is null)
            {
                cart.RemoveItem(item.Id);
                changed = true;
                continue;
            }

            if (variant is not null)
                availableStock = variant.StockQuantity;

            if (availableStock <= 0)
            {
                cart.RemoveItem(item.Id);
                changed = true;
                continue;
            }

            var optionsAdditionalPrice =
                ProductOptionSelection.GetSnapshotAdditionalPrice(item.SelectedOptionsJson);

            var originalUnitPrice = variant is not null
                ? Money.Create(variant.Price, product.Price.Currency)
                : product.Price;

            var pricing = await _promotionPricingService.CalculateAsync(
                product.BusinessId, product.Id, originalUnitPrice, cancellationToken);

            var finalPriceWithOptions = Money.Create(
                pricing.FinalUnitPrice.Amount + optionsAdditionalPrice,
                pricing.FinalUnitPrice.Currency);

            if (!item.UnitPrice.Equals(finalPriceWithOptions))
            {
                var priceResult = cart.UpdateItemPrice(item.Id, finalPriceWithOptions);
                changed |= priceResult.IsSuccess;
            }

            var stockKey = (item.ProductId.Value, item.VariantId);
            var alreadyAllocated = allocatedCartStock.GetValueOrDefault(stockKey);
            var remainingStock = Math.Max(0, availableStock - alreadyAllocated);

            if (remainingStock <= 0)
            {
                cart.RemoveItem(item.Id);
                changed = true;
                continue;
            }

            if (item.Quantity.Value > remainingStock)
            {
                var quantityResult = cart.ChangeItemQuantity(
                    item.Id,
                    Quantity.Create(remainingStock),
                    finalPriceWithOptions);
                changed |= quantityResult.IsSuccess;
            }

            stockLimitByCartItemId[item.Id] = remainingStock;
            allocatedCartStock[stockKey] = alreadyAllocated +
                Math.Min(item.Quantity.Value, remainingStock);
        }

        if (changed)
            await _unitOfWork.SaveChangesAsync(cancellationToken);

        var items = new List<CartItemResponse>();
        foreach (var item in cart.Items)
        {
            var product = await _productRepository.GetByIdAsync(item.ProductId, cancellationToken);
            var variant = item.VariantId.HasValue
                ? product?.Variants.FirstOrDefault(x => x.Id == item.VariantId.Value)
                : null;

            var stockQuantity = stockLimitByCartItemId.GetValueOrDefault(
                item.Id,
                variant?.StockQuantity ?? product?.StockQuantity ?? 0);
            var name = product?.Name.Value ?? "Ürün mevcut değil";
            if (variant is not null)
                name = $"{name} - {variant.Name}";

            items.Add(new CartItemResponse(
                item.Id,
                item.ProductId.Value,
                item.VariantId,
                item.UnitPrice.Amount,
                item.UnitPrice.Currency,
                item.Quantity.Value,
                item.TotalPrice,
                stockQuantity,
                product?.Status.ToString() ?? "Unavailable",
                product?.BusinessId.Value ?? Guid.Empty,
                name,
                product?.ImageUrl,
                ProductOptionSelection.Read(item.SelectedOptionsJson)));
        }

        return Result<GetCartResponse>.Success(new GetCartResponse(
            cart.Id.Value, cart.TotalItems, cart.TotalAmount, items));
    }
}
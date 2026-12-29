using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Models;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Carts;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Promotions.ValueObjects;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Sales.Orders.Commands.CreateOrder;

internal sealed class CreateOrderCommandHandler
    : IRequestHandler<CreateOrderCommand, Result<CreateOrderResponse>>
{
    private readonly ICartRepository _cartRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessDbContext _businessDbContext;
    private readonly IPromotionPricingService _promotionPricingService;

    public CreateOrderCommandHandler(
        ICartRepository cartRepository,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IBusinessDbContext businessDbContext,
        IPromotionPricingService promotionPricingService)
    {
        _cartRepository = cartRepository;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _businessDbContext = businessDbContext;
        _promotionPricingService = promotionPricingService;
    }

    internal static async Task<Dictionary<ProductId, Product>> LoadCheckoutProductsAsync(
        IBusinessDbContext db, ProductId[] ids, CancellationToken ct)
    {
        // Split collection reads while sharing the unit of work's identity map.
        var products = db.Products.Where(p => ids.Contains(p.Id));
        await products.Include(p => p.OptionGroups).ThenInclude(g => g.Options).LoadAsync(ct);
        return await products.Include(p => p.Variants).ToDictionaryAsync(p => p.Id, ct);
    }

    public async Task<Result<CreateOrderResponse>> Handle(
        CreateOrderCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (userId is null)
            return Result<CreateOrderResponse>.Failure(new Error("Order.AuthenticationRequired", "Sign in to place an order."));

        var cart = await _cartRepository.GetActiveByUserAsync(
            userId,
            cancellationToken);

        if (cart is null)
            return Result<CreateOrderResponse>.Failure(OrderErrors.CartNotFound);

        if (!cart.Items.Any())
            return Result<CreateOrderResponse>.Failure(OrderErrors.EmptyOrder);

        var addressResult = DeliveryAddress.Create(
            request.FullName,
            request.PhoneNumber,
            request.AddressLine,
            request.City,
            request.District,
            request.PostalCode,
            request.Neighborhood,
            request.Street,
            request.BuildingNumber,
            request.ApartmentNumber,
            request.Latitude,
            request.Longitude);

        if (addressResult.IsFailure)
            return Result<CreateOrderResponse>.Failure(addressResult.Error);

        var deliveryAddress = addressResult.Value!;
        var productIds = cart.Items.Select(x => x.ProductId).Distinct().ToArray();
        var productsById = await LoadCheckoutProductsAsync(_businessDbContext, productIds, cancellationToken);
        foreach (var cartItem in cart.Items)
        {
            if (!productsById.TryGetValue(cartItem.ProductId, out var product))
                return Result<CreateOrderResponse>.Failure(OrderErrors.ProductNotFound);

            if (product.Status != ProductStatus.Active || product.IsDeleted)
                return Result<CreateOrderResponse>.Failure(OrderErrors.ProductNotAvailable);

            if (cartItem.VariantId.HasValue &&
                !product.Variants.Any(x =>
                    x.Id == cartItem.VariantId.Value && x.IsActive))
            {
                return Result<CreateOrderResponse>.Failure(OrderErrors.ProductNotAvailable);
            }

        }

        var cartGroups = cart.Items
            .GroupBy(x => productsById[x.ProductId].BusinessId)
            .ToList();

        if (cartGroups.Count == 0)
            return Result<CreateOrderResponse>.Failure(OrderErrors.EmptyOrder);

        var businessIds = cartGroups.Select(g => g.Key).ToArray();
        var businessesById = await _businessDbContext.Businesses
            .Where(b => businessIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);

        foreach (var group in cartGroups)
        {
            var businessId = group.Key;
            if (businessId == default)
            {
                return Result<CreateOrderResponse>.Failure(
                    new Error("Order.BusinessNotFound", "A product has no valid business."));
            }

            if (!businessesById.TryGetValue(businessId, out var business))
            {
                return Result<CreateOrderResponse>.Failure(
                    new Error("Order.BusinessNotFound", "A business in the cart could not be found."));
            }

            if (business.Status != BusinessStatus.Active ||
                !business.IsApproved ||
                string.IsNullOrWhiteSpace(business.IyzicoSubMerchantKey) ||
                !string.Equals(
                    business.IyzicoSubMerchantStatus,
                    "SUCCESS",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Result<CreateOrderResponse>.Failure(
                    new Error(
                        "Order.BusinessNotAvailable",
                        "A business in the cart is not approved and ready to accept orders."));
            }

        }

        var currencies = cart.Items
            .Select(x => productsById[x.ProductId].Price.Currency)
            .Distinct()
            .ToList();

        if (currencies.Count != 1)
        {
            return Result<CreateOrderResponse>.Failure(
                new Error(
                    "Order.MixedCurrencies",
                    "Products from different currencies cannot be checked out together."));
        }

        var pricingByItem =
            new Dictionary<Guid, (PromotionPricingResult Pricing, decimal AdditionalPrice)>();

        foreach (var cartItem in cart.Items)
        {
            var product = productsById[cartItem.ProductId];
            if (!ProductOptionSelection.AreStillValid(
                product,
                cartItem.SelectedOptionsJson,
                out var additionalPrice))
            {
                return Result<CreateOrderResponse>.Failure(new Error(
                    "Order.ProductOptionsChanged",
                    "A selected product option is no longer available or its price changed. Refresh your cart and select the options again."));
            }

            var variant = cartItem.VariantId.HasValue
                ? product.Variants.FirstOrDefault(x =>
                    x.Id == cartItem.VariantId.Value && x.IsActive)
                : null;

            Money originalUnitPrice = variant is not null
                ? Money.Create(variant.Price, product.Price.Currency)
                : product.Price;

            var pricing = await _promotionPricingService.CalculateAsync(
                product.BusinessId,
                product.Id,
                originalUnitPrice,
                cancellationToken);

            pricingByItem[cartItem.Id] = (pricing, additionalPrice);
        }

        var checkoutId = Guid.NewGuid();
        var createdOrders = new List<Order>();

        try
        {
            await _businessDbContext.ExecuteInSerializableTransactionAsync(
                async ct =>
                {
                    foreach (var group in cartGroups)
                    {
                        var businessId = group.Key;
                        var business = businessesById[businessId];
                        var groupItems = group.ToList();

                        var subtotal = groupItems.Sum(cartItem =>
                            (pricingByItem[cartItem.Id].Pricing.FinalUnitPrice.Amount +
                             pricingByItem[cartItem.Id].AdditionalPrice) * cartItem.Quantity!.Value);

                        var shippingFee =
                            business.FreeShippingThreshold.HasValue &&
                            subtotal >= business.FreeShippingThreshold.Value
                                ? 0m
                                : business.ShippingFee;

                        var branches = await _businessDbContext.Branches
                            .Where(x => x.BusinessId == businessId && x.IsActive)
                            .ToListAsync(ct);

                        if (branches.Count == 0)
                            throw new OrderCreationException(OrderErrors.ProductNotAvailable);

                        var branchIds = branches.Select(x => x.Id).ToList();

                        var branchInventories = await _businessDbContext.BranchInventories
                            .Where(x => branchIds.Contains(x.BranchId))
                            .ToListAsync(ct);

                        var stockRequirements = groupItems
                            .GroupBy(x => new { x.ProductId, x.VariantId })
                            .Select(items => new InventoryStockRequirement(
                                items.Key.ProductId,
                                items.Key.VariantId,
                                items.Sum(x => x.Quantity!.Value)))
                            .ToList();

                        var requiredProductIds = stockRequirements
                            .Select(x => x.ProductId)
                            .ToArray();

                        var branchLots = await _businessDbContext.InventoryLots
                            .Where(x =>
                                branchIds.Contains(x.BranchId) &&
                                requiredProductIds.Contains(x.ProductId))
                            .ToListAsync(ct);

                        bool HasRequiredStock(Branch branch) =>
                            InventoryLotOrderAllocator.HasRequiredStock(
                                branch.Id,
                                stockRequirements,
                                branchInventories,
                                branchLots,
                                DateOnly.FromDateTime(DateTime.UtcNow));

                        var eligibleBranches = branches
                            .Where(HasRequiredStock)
                            .ToList();

                        Branch? selectedBranch = null;

                        if (deliveryAddress.Latitude.HasValue &&
                            deliveryAddress.Longitude.HasValue)
                        {
                            double DistanceInKm(Branch branch)
                            {
                                const double earthRadiusKm = 6371d;
                                var lat1 = (double)deliveryAddress.Latitude.Value * Math.PI / 180d;
                                var lat2 = (double)branch.Latitude!.Value * Math.PI / 180d;
                                var deltaLat = lat2 - lat1;
                                var deltaLon =
                                    ((double)branch.Longitude!.Value -
                                     (double)deliveryAddress.Longitude.Value) * Math.PI / 180d;

                                var a =
                                    Math.Pow(Math.Sin(deltaLat / 2d), 2d) +
                                    Math.Cos(lat1) * Math.Cos(lat2) *
                                    Math.Pow(Math.Sin(deltaLon / 2d), 2d);

                                return earthRadiusKm * 2d * Math.Atan2(
                                    Math.Sqrt(a),
                                    Math.Sqrt(1d - a));
                            }

                            selectedBranch = eligibleBranches
                                .Where(x => x.Latitude.HasValue && x.Longitude.HasValue)
                                .OrderBy(DistanceInKm)
                                .FirstOrDefault();

                            selectedBranch ??= eligibleBranches.FirstOrDefault(x => x.IsMain);
                        }
                        else
                        {
                            selectedBranch = eligibleBranches.FirstOrDefault(x => x.IsMain);
                        }

                        if (selectedBranch is null)
                            throw new OrderCreationException(OrderErrors.InsufficientStock);

                        var orderResult = Order.Create(
                            userId,
                            businessId,
                            selectedBranch.Id,
                            deliveryAddress,
                            shippingFee,
                            checkoutId);

                        if (orderResult.IsFailure)
                            throw new OrderCreationException(orderResult.Error);

                        var order = orderResult.Value!;

                        foreach (var cartItem in groupItems)
                        {
                            var product = productsById[cartItem.ProductId];
                            var variant = cartItem.VariantId.HasValue
                                ? product.Variants.FirstOrDefault(x =>
                                    x.Id == cartItem.VariantId.Value && x.IsActive)
                                : null;

                            if (cartItem.VariantId.HasValue && variant is null)
                                throw new OrderCreationException(OrderErrors.ProductNotAvailable);

                            var itemPricing = pricingByItem[cartItem.Id];
                            var pricing = itemPricing.Pricing;
                            var originalUnitPriceWithOptions = Money.Create(
                                pricing.OriginalUnitPrice.Amount + itemPricing.AdditionalPrice,
                                pricing.OriginalUnitPrice.Currency);
                            var finalUnitPriceWithOptions = Money.Create(
                                pricing.FinalUnitPrice.Amount + itemPricing.AdditionalPrice,
                                pricing.FinalUnitPrice.Currency);

                            var addItemResult = order.AddItem(
                                product.Id,
                                product.Name.Value,
                                originalUnitPriceWithOptions,
                                pricing.DiscountAmount,
                                finalUnitPriceWithOptions,
                                cartItem.Quantity!.Value,
                                cartItem.VariantId,
                                variant?.Name,
                                pricing.PromotionId,
                                pricing.PromotionName,
                                cartItem.SelectedOptionsJson);

                            if (addItemResult.IsFailure)
                                throw new OrderCreationException(addItemResult.Error);
                        }

                        var allocationTimeUtc = DateTime.UtcNow;
                        if (!InventoryLotOrderAllocator.Allocate(
                            order,
                            selectedBranch.Id,
                            stockRequirements,
                            branchInventories,
                            branchLots,
                            _businessDbContext,
                            DateOnly.FromDateTime(allocationTimeUtc),
                            allocationTimeUtc))
                        {
                            throw new OrderCreationException(OrderErrors.InsufficientStock);
                        }

                        foreach (var requirement in stockRequirements)
                        {
                            var inventory = branchInventories.FirstOrDefault(x =>
                                x.BranchId == selectedBranch.Id &&
                                x.ProductId == requirement.ProductId &&
                                x.VariantId == requirement.VariantId);

                            if (inventory is null)
                                throw new OrderCreationException(OrderErrors.InsufficientStock);

                            inventory.DecreaseStock(requirement.Quantity);
                        }

                        await _orderRepository.AddAsync(order, ct);
                        createdOrders.Add(order);
                    }

                    await _unitOfWork.SaveChangesAsync(ct);
                },
                cancellationToken);
        }
        catch (OrderCreationException exception)
        {
            return Result<CreateOrderResponse>.Failure(exception.Error);
        }

        if (createdOrders.Count != cartGroups.Count)
        {
            return Result<CreateOrderResponse>.Failure(
                new Error("Order.CheckoutIncomplete", "Not all store orders were created."));
        }

        var primaryOrder = createdOrders
            .OrderBy(order => order.Id.Value)
            .First();
        var subOrders = createdOrders
            .Select(order => new CreateOrderSubOrderResponse(
                order.Id.Value,
                order.BusinessId.Value,
                order.TotalAmount,
                order.ShippingFee,
                order.Items.Sum(x => x.Quantity),
                order.Status.ToString()))
            .ToList();

        return Result<CreateOrderResponse>.Success(
            new CreateOrderResponse(
                primaryOrder.Id.Value,
                createdOrders.Sum(x => x.TotalAmount),
                createdOrders.Sum(x => x.ShippingFee),
                primaryOrder.Status.ToString(),
                createdOrders.Sum(x => x.Items.Sum(item => item.Quantity)),
                checkoutId,
                subOrders));
    }

    private sealed class OrderCreationException : Exception
    {
        public OrderCreationException(Error error)
            : base(error.Description)
        {
            Error = error;
        }

        public Error Error { get; }
    }
}

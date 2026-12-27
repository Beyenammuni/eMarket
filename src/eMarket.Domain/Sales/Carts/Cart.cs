using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Carts.Entities;
using eMarket.Domain.Sales.Carts.Events;
using eMarket.Domain.Sales.Carts.ValueObjects;
using eMarket.SharedKernel.Common;
using eMarket.SharedKernel.DomainEvent;
using eMarket.SharedKernel.Results;

namespace eMarket.Domain.Sales.Carts;

public sealed class Cart : AggregateRoot<CartId>
{
    private readonly List<CartItem> _items = [];

    private Cart() { }

    private Cart(CartId id, UserId userId)
    {
        Id = id;
        UserId = userId;
        Status = CartStatus.Active;
        CreatedAt = DateTime.UtcNow;
    }

    public CartId Id { get; private set; } = default!;
    public UserId UserId { get; private set; } = default!;
    public CartStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public IReadOnlyCollection<CartItem> Items => _items.AsReadOnly();
    public decimal TotalAmount => _items.Sum(x => x.TotalPrice);
    public int TotalItems => _items.Sum(x => x.Quantity.Value);

    public static Result<Cart> Create(UserId userId)
    {
        var cart = new Cart(CartId.New(), userId);
        cart.AddDomainEvent(new CartCreatedDomainEvent(cart.Id));
        return Result<Cart>.Success(cart);
    }

    public Result Clear()
    {
        if (Status != CartStatus.Active)
            return Result.Failure(CartErrors.AlreadyCheckedOut);
        if (_items.Count == 0)
            return Result.Failure(CartErrors.EmptyCart);

        _items.Clear();
        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new CartClearedDomainEvent(Id));
        return Result.Success();
    }

    public Result AddItem(
        ProductId productId,
        Guid? variantId,
        string? variantName,
        Money unitPrice,
        Quantity quantity,
        int availableStock,
        string selectedOptionsJson = "[]")
    {
        if (Status != CartStatus.Active)
            return Result.Failure(CartErrors.AlreadyCheckedOut);

        // Each distinct option combination is a separate cart line.
        var existingItem = _items.FirstOrDefault(x =>
            x.ProductId == productId &&
            x.VariantId == variantId &&
            string.Equals(x.SelectedOptionsJson, selectedOptionsJson, StringComparison.Ordinal));

        if (existingItem is not null &&
            existingItem.SelectedOptionsJson != selectedOptionsJson)
        {
            return Result.Failure(new Error(
                "Cart.ProductOptionsConflict",
                "This product and variant are already in the cart with different options. Remove the existing item before choosing different options."));
        }

        if (existingItem is not null)
        {
            var newQuantity = existingItem.Quantity.Value + quantity.Value;
            if (newQuantity > availableStock)
                return Result.Failure(CartErrors.InsufficientStock);

            existingItem.IncreaseQuantity(quantity.Value);
            existingItem.UpdatePrice(unitPrice);
            UpdatedAt = DateTime.UtcNow;
            return Result.Success();
        }

        if (quantity.Value > availableStock)
            return Result.Failure(CartErrors.InsufficientStock);

        _items.Add(new CartItem(
            Id, productId, variantId, variantName,
            unitPrice, quantity, selectedOptionsJson));
            Id,
            productId,
            variantId,
            variantName,
            unitPrice,
            quantity,
            selectedOptionsJson));

        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new CartItemAddedDomainEvent(Id, productId));
        return Result.Success();
    }

    public Result RemoveItem(Guid cartItemId)
    {
        if (Status != CartStatus.Active)
            return Result.Failure(CartErrors.AlreadyCheckedOut);

        var item = _items.FirstOrDefault(x => x.Id == cartItemId);
        if (item is null)
            return Result.Failure(CartErrors.ProductNotFound);

        _items.Remove(item);
        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new CartItemRemovedDomainEvent(Id, item.ProductId));
        return Result.Success();
    }

    public Result ChangeItemQuantity(
        Guid cartItemId,
        Quantity quantity,
        Money unitPrice)
    {
        if (Status != CartStatus.Active)
            return Result.Failure(CartErrors.AlreadyCheckedOut);

        var item = _items.FirstOrDefault(x => x.Id == cartItemId);
        if (item is null)
            return Result.Failure(CartErrors.ProductNotFound);

        item.ChangeQuantity(quantity);
        item.UpdatePrice(unitPrice);
        UpdatedAt = DateTime.UtcNow;
        AddDomainEvent(new CartItemQuantityChangedDomainEvent(Id, item.ProductId, quantity));
        return Result.Success();
    }

    public Result UpdateItemPrice(Guid cartItemId, Money unitPrice)
    {
        if (Status != CartStatus.Active)
            return Result.Failure(CartErrors.AlreadyCheckedOut);

        var item = _items.FirstOrDefault(x => x.Id == cartItemId);
        if (item is null)
            return Result.Failure(CartErrors.ProductNotFound);

        item.UpdatePrice(unitPrice);
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    // Compatibility overloads for existing internal callers/tests. New API flows must use CartItemId.
    public Result RemoveItem(ProductId productId, Guid? variantId = null)
    {
        var item = _items.FirstOrDefault(x =>
            x.ProductId == productId && x.VariantId == variantId);
        return item is null ? Result.Failure(CartErrors.ProductNotFound) : RemoveItem(item.Id);
    }

    public Result ChangeItemQuantity(
        ProductId productId, Quantity quantity, Money unitPrice, Guid? variantId = null)
    {
        var item = _items.FirstOrDefault(x =>
            x.ProductId == productId && x.VariantId == variantId);
        return item is null
            ? Result.Failure(CartErrors.ProductNotFound)
            : ChangeItemQuantity(item.Id, quantity, unitPrice);
    }

    public Result UpdateItemPrice(ProductId productId, Money unitPrice, Guid? variantId = null)
    {
        var item = _items.FirstOrDefault(x =>
            x.ProductId == productId && x.VariantId == variantId);
        return item is null
            ? Result.Failure(CartErrors.ProductNotFound)
            : UpdateItemPrice(item.Id, unitPrice);
    }

    public Result Checkout()
    {
        if (Status == CartStatus.CheckedOut)
            return Result.Failure(CartErrors.AlreadyCheckedOut);
        if (_items.Count == 0)
            return Result.Failure(CartErrors.EmptyCart);

        Status = CartStatus.CheckedOut;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }
}
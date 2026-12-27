using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Carts;
using eMarket.Domain.Sales.Carts.Events;
using eMarket.Domain.Sales.Carts.ValueObjects;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Sales.Carts;

public class CartTests
{
    [Fact]
    public void Create_Should_Create_Cart()
    {
        var userId = UserId.New();

        var result = Cart.Create(userId);

        result.IsSuccess.Should().BeTrue();

        var cart = result.Value;

        cart.UserId.Should().Be(userId);
        cart.Status.Should().Be(CartStatus.Active);
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public void Create_Should_Raise_CartCreatedDomainEvent()
    {
        var cart = CreateCart();

        cart.DomainEvents.Should()
            .ContainSingle(x => x is CartCreatedDomainEvent);
    }

    [Fact]
    public void AddItem_Should_Add_Item()
    {
        var cart = CreateCart();
        var productId = ProductId.New();

        var result = cart.AddItem(
            productId,
            null,
            null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2),
            10);

        result.IsSuccess.Should().BeTrue();
        cart.Items.Should().ContainSingle();

        var item = cart.Items.First();
        item.ProductId.Should().Be(productId);
        item.VariantId.Should().BeNull();
        item.VariantName.Should().BeNull();
        item.Quantity.Value.Should().Be(2);
    }

    [Fact]
    public void AddItem_Should_Raise_DomainEvent()
    {
        var cart = CreateCart();
        cart.ClearDomainEvents();

        var result = cart.AddItem(
            ProductId.New(),
            null,
            null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2),
            10);

        result.IsSuccess.Should().BeTrue();

        cart.DomainEvents.Should()
            .ContainSingle(x => x is CartItemAddedDomainEvent);
    }

    [Fact]
    public void AddItem_Should_Fail_When_Quantity_Is_Invalid()
    {
        var cart = CreateCart();

        var act = () => cart.AddItem(
            ProductId.New(),
            null,
            null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(0),
            10);

        act.Should()
            .Throw<ArgumentException>()
            .WithMessage("Quantity must be greater than zero.");
    }

    [Fact]
    public void AddItem_Should_Fail_When_Quantity_Exceeds_Stock()
    {
        var cart = CreateCart();

        var result = cart.AddItem(
            ProductId.New(),
            null,
            null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(3),
            2);

        result.IsFailure.Should().BeTrue();
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public void AddItem_Should_Keep_Different_Variants_As_Separate_Items()
    {
        var cart = CreateCart();
        var productId = ProductId.New();
        var firstVariantId = Guid.NewGuid();
        var secondVariantId = Guid.NewGuid();
        var price = Money.Create(100m, Currency.TRY);

        cart.AddItem(
            productId, firstVariantId, "500 g",
            price, Quantity.Create(1), 10);

        cart.AddItem(
            productId, secondVariantId, "1 kg",
            price, Quantity.Create(1), 10);

        cart.Items.Should().HaveCount(2);
        cart.Items.Select(x => x.VariantId)
            .Should().Contain(new Guid?[] { firstVariantId, secondVariantId });
    }

    [Fact]
    public void AddItem_Should_Increase_Quantity_For_Same_Variant()
    {
        var cart = CreateCart();
        var productId = ProductId.New();
        var variantId = Guid.NewGuid();
        var price = Money.Create(100m, Currency.TRY);

        cart.AddItem(
            productId, variantId, "500 g",
            price, Quantity.Create(2), 10);

        cart.AddItem(
            productId, variantId, "500 g",
            price, Quantity.Create(3), 10);

        cart.Items.Should().ContainSingle();
        cart.Items.First().Quantity.Value.Should().Be(5);
    }

    [Fact]
    public void AddItem_Should_Keep_Different_Option_Combinations_As_Separate_Items()
    {
        var cart = CreateCart();
        var productId = ProductId.New();
        var price = Money.Create(125m, Currency.TRY);

        cart.AddItem(productId, null, null, price, Quantity.Create(1), 10, "[{\\"optionId\\":\\"a\\"}]");
        cart.AddItem(productId, null, null, price, Quantity.Create(2), 10, "[{\\"optionId\\":\\"b\\"}]");

        cart.Items.Should().HaveCount(2);
        cart.Items.Select(x => x.Quantity.Value).Should().BeEquivalentTo(new[] { 1, 2 });
    }

    [Fact]
    public void AddItem_Should_Merge_The_Same_Option_Combination()
    {
        var cart = CreateCart();
        var productId = ProductId.New();
        var price = Money.Create(125m, Currency.TRY);
        const string options = "[{\\"optionId\\":\\"a\\"}]";

        cart.AddItem(productId, null, null, price, Quantity.Create(1), 10, options);
        cart.AddItem(productId, null, null, price, Quantity.Create(2), 10, options);

        cart.Items.Should().ContainSingle();
        cart.Items.Single().Quantity.Value.Should().Be(3);
    }

    [Fact]
    public void RemoveItem_ByCartItemId_Should_Remove_Only_Selected_Combination()
    {
        var cart = CreateCart();
        var productId = ProductId.New();
        var price = Money.Create(125m, Currency.TRY);

        cart.AddItem(productId, null, null, price, Quantity.Create(1), 10, "[{\\"optionId\\":\\"a\\"}]");
        cart.AddItem(productId, null, null, price, Quantity.Create(1), 10, "[{\\"optionId\\":\\"b\\"}]");
        var selectedLineId = cart.Items.First().Id;

        var result = cart.RemoveItem(selectedLineId);

        result.IsSuccess.Should().BeTrue();
        cart.Items.Should().ContainSingle();
        cart.Items.Single().SelectedOptionsJson.Should().Contain("\\"b\\"");
    }

    [Fact]
    public void RemoveItem_Should_Remove_Item()
    {
        var cart = CreateCart();
        var productId = ProductId.New();

        cart.AddItem(
            productId, null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        var result = cart.RemoveItem(productId);

        result.IsSuccess.Should().BeTrue();
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public void RemoveItem_Should_Raise_DomainEvent()
    {
        var cart = CreateCart();
        var productId = ProductId.New();

        cart.AddItem(
            productId, null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        cart.ClearDomainEvents();

        var result = cart.RemoveItem(productId);

        result.IsSuccess.Should().BeTrue();
        cart.DomainEvents.Should()
            .ContainSingle(x => x is CartItemRemovedDomainEvent);
    }

    [Fact]
    public void RemoveItem_Should_Fail_When_Product_Not_Found()
    {
        var cart = CreateCart();

        var result = cart.RemoveItem(ProductId.New());

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void ChangeItemQuantity_Should_Change_Quantity()
    {
        var cart = CreateCart();
        var productId = ProductId.New();

        cart.AddItem(
            productId, null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        var result = cart.ChangeItemQuantity(
            productId, Quantity.Create(5), Money.Create(100m, Currency.TRY));

        result.IsSuccess.Should().BeTrue();
        cart.Items.First().Quantity.Value.Should().Be(5);
    }

    [Fact]
    public void ChangeItemQuantity_Should_Raise_DomainEvent()
    {
        var cart = CreateCart();
        var productId = ProductId.New();

        cart.AddItem(
            productId, null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        cart.ClearDomainEvents();

        var result = cart.ChangeItemQuantity(
            productId, Quantity.Create(5), Money.Create(100m, Currency.TRY));

        result.IsSuccess.Should().BeTrue();
        cart.DomainEvents.Should()
            .ContainSingle(x => x is CartItemQuantityChangedDomainEvent);
    }

    [Fact]
    public void Clear_Should_Remove_All_Items()
    {
        var cart = CreateCart();

        cart.AddItem(
            ProductId.New(), null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        cart.AddItem(
            ProductId.New(), null, null,
            Money.Create(200m, Currency.TRY),
            Quantity.Create(1), 10);

        var result = cart.Clear();

        result.IsSuccess.Should().BeTrue();
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public void Clear_Should_Raise_DomainEvent()
    {
        var cart = CreateCart();

        cart.AddItem(
            ProductId.New(), null, null,
            Money.Create(100m, Currency.TRY),
            Quantity.Create(2), 10);

        cart.ClearDomainEvents();

        var result = cart.Clear();

        result.IsSuccess.Should().BeTrue();
        cart.DomainEvents.Should()
            .ContainSingle(x => x is CartClearedDomainEvent);
    }

    [Fact]
    public void Clear_Should_Fail_When_Cart_Is_Empty()
    {
        var cart = CreateCart();

        var result = cart.Clear();

        result.IsFailure.Should().BeTrue();
    }

    private static Cart CreateCart()
    {
        return Cart.Create(UserId.New()).Value;
    }
}

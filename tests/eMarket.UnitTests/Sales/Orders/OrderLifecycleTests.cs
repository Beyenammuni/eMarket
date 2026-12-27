using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.Events;
using eMarket.Domain.Sales.Orders.ValueObjects;

namespace eMarket.UnitTests.Sales.Orders;

public sealed class OrderLifecycleTests
{
    private static Order CreateOrder()
    {
        var address = DeliveryAddress.Create(
            "Customer", "+905551112233", "Main Street 10",
            "Sanliurfa", "Haliliye", "63000", "Central",
            "Main Street", "10", "2", null, null);

        Assert.True(address.IsSuccess);
        var result = Order.Create(
            UserId.New(), BusinessId.New(), BranchId.New(), address.Value!, 25m);

        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private static void AddOneItem(Order order)
    {
        var money = Money.Create(100m, Currency.TRY);
        var result = order.AddItem(
            ProductId.New(), "Test product", money,
            Money.Zero(Currency.TRY), money, 1);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Create_StartsPendingPayment_AndRaisesCreatedEvent()
    {
        var order = CreateOrder();
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Contains(order.DomainEvents, e => e is OrderCreatedDomainEvent);
    }

    [Fact]
    public void MarkAsPaid_RequiresItems_AndRaisesPaymentEvents()
    {
        var order = CreateOrder();
        order.ClearDomainEvents();

        var emptyResult = order.MarkAsPaid();
        Assert.True(emptyResult.IsFailure);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.DomainEvents);

        AddOneItem(order);
        var result = order.MarkAsPaid();

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Contains(order.DomainEvents,
            e => e is OrderStatusChangedDomainEvent statusEvent && statusEvent.Status == OrderStatus.Paid);
        Assert.Contains(order.DomainEvents, e => e is OrderPaidDomainEvent);
    }

    [Fact]
    public void StartProcessing_OnlyAllowsPaidOrders_AndRaisesStatusEvent()
    {
        var order = CreateOrder();
        order.ClearDomainEvents();
        var invalid = order.StartProcessing();
        Assert.True(invalid.IsFailure);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.DomainEvents);

        AddOneItem(order);
        Assert.True(order.MarkAsPaid().IsSuccess);
        order.ClearDomainEvents();
        var result = order.StartProcessing();

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Processing, order.Status);
        Assert.Contains(order.DomainEvents,
            e => e is OrderStatusChangedDomainEvent statusEvent && statusEvent.Status == OrderStatus.Processing);
    }

    [Fact]
    public void Ship_OnlyAllowsProcessingOrders_AndRaisesStatusEvent()
    {
        var order = CreateOrder();
        order.ClearDomainEvents();
        var invalid = order.Ship();
        Assert.True(invalid.IsFailure);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.DomainEvents);

        AddOneItem(order);
        Assert.True(order.MarkAsPaid().IsSuccess);
        Assert.True(order.StartProcessing().IsSuccess);
        order.ClearDomainEvents();
        var result = order.Ship();

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Contains(order.DomainEvents,
            e => e is OrderStatusChangedDomainEvent statusEvent && statusEvent.Status == OrderStatus.Shipped);
    }

    [Fact]
    public void Deliver_OnlyAllowsShippedOrders_AndRaisesStatusEvent()
    {
        var order = CreateOrder();
        order.ClearDomainEvents();
        var invalid = order.Deliver();
        Assert.True(invalid.IsFailure);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.DomainEvents);

        AddOneItem(order);
        Assert.True(order.MarkAsPaid().IsSuccess);
        Assert.True(order.StartProcessing().IsSuccess);
        Assert.True(order.Ship().IsSuccess);
        order.ClearDomainEvents();
        var result = order.Deliver();

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Contains(order.DomainEvents,
            e => e is OrderStatusChangedDomainEvent statusEvent && statusEvent.Status == OrderStatus.Delivered);
    }

    [Fact]
    public void Cancel_RaisesStatusAndCancellationEvents()
    {
        var order = CreateOrder();
        order.ClearDomainEvents();
        var result = order.Cancel();

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Contains(order.DomainEvents,
            e => e is OrderStatusChangedDomainEvent statusEvent && statusEvent.Status == OrderStatus.Cancelled);
        Assert.Contains(order.DomainEvents, e => e is OrderCancelledDomainEvent);
    }

    [Fact]
    public void Cancel_IsRejectedAfterShipment_AndAfterDelivery()
    {
        var shippedOrder = CreateOrder();
        AddOneItem(shippedOrder);
        Assert.True(shippedOrder.MarkAsPaid().IsSuccess);
        Assert.True(shippedOrder.StartProcessing().IsSuccess);
        Assert.True(shippedOrder.Ship().IsSuccess);
        shippedOrder.ClearDomainEvents();

        var shippedResult = shippedOrder.Cancel();
        Assert.True(shippedResult.IsFailure);
        Assert.Equal(OrderStatus.Shipped, shippedOrder.Status);
        Assert.Empty(shippedOrder.DomainEvents);

        var deliveredOrder = CreateOrder();
        AddOneItem(deliveredOrder);
        Assert.True(deliveredOrder.MarkAsPaid().IsSuccess);
        Assert.True(deliveredOrder.StartProcessing().IsSuccess);
        Assert.True(deliveredOrder.Ship().IsSuccess);
        Assert.True(deliveredOrder.Deliver().IsSuccess);
        deliveredOrder.ClearDomainEvents();

        var deliveredResult = deliveredOrder.Cancel();
        Assert.True(deliveredResult.IsFailure);
        Assert.Equal(OrderStatus.Delivered, deliveredOrder.Status);
        Assert.Empty(deliveredOrder.DomainEvents);
    }
}

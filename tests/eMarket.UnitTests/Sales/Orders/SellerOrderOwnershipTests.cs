using eMarket.Application.Catalog.Categories.Commands.UpdateCategory;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Sales.Orders.Commands.Deliver;
using eMarket.Application.Sales.Orders.Commands.Ship;
using eMarket.Application.Sales.Orders.Commands.StartProcessing;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;

namespace eMarket.UnitTests.Sales.Orders;

public sealed class SellerOrderOwnershipTests
{
    [Fact]
    public async Task Seller_cannot_process_another_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Paid);
        var handler = CreateStartProcessingHandler(order, BusinessId.New(), out var unitOfWork);

        var result = await handler.Handle(
            new StartProcessingCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(0, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Seller_can_process_own_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Paid);
        var handler = CreateStartProcessingHandler(order, order.BusinessId, out var unitOfWork);

        var result = await handler.Handle(
            new StartProcessingCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Processing, order.Status);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Seller_cannot_ship_another_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Processing);
        var handler = CreateShipHandler(order, BusinessId.New(), out var unitOfWork);

        var result = await handler.Handle(
            new ShipCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderStatus.Processing, order.Status);
        Assert.Equal(0, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Seller_can_ship_own_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Processing);
        var handler = CreateShipHandler(order, order.BusinessId, out var unitOfWork);

        var result = await handler.Handle(
            new ShipCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Seller_cannot_deliver_another_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Shipped);
        var handler = CreateDeliverHandler(order, BusinessId.New(), out var unitOfWork);

        var result = await handler.Handle(
            new DeliverCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal(0, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Seller_can_deliver_own_business_order()
    {
        var order = CreateOrderWithStatus(OrderStatus.Shipped);
        var handler = CreateDeliverHandler(order, order.BusinessId, out var unitOfWork);

        var result = await handler.Handle(
            new DeliverCommand(order.Id.Value),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    private static Order CreateOrderWithStatus(OrderStatus status)
    {
        var address = DeliveryAddress.Create(
            "Customer", "+905551112233", "Main Street 10",
            "Sanliurfa", "Haliliye", "63000", "Central",
            "Main Street", "10", "2", null, null);

        Assert.True(address.IsSuccess);

        var result = Order.Create(
            UserId.New(),
            BusinessId.New(),
            BranchId.New(),
            address.Value!,
            0m);

        Assert.True(result.IsSuccess);
        var order = result.Value!;

        var money = Money.Create(100m, Currency.TRY);
        Assert.True(order.AddItem(
            ProductId.New(),
            "Test product",
            money,
            Money.Zero(Currency.TRY),
            money,
            1).IsSuccess);

        Assert.True(order.MarkAsPaid().IsSuccess);
        if (status is OrderStatus.Processing or OrderStatus.Shipped)
            Assert.True(order.StartProcessing().IsSuccess);
        if (status == OrderStatus.Shipped)
            Assert.True(order.Ship().IsSuccess);

        return order;
    }

    private static StartProcessingCommandHandler CreateStartProcessingHandler(
        Order order,
        BusinessId businessId,
        out FakeUnitOfWork unitOfWork)
    {
        unitOfWork = new FakeUnitOfWork();
        return new StartProcessingCommandHandler(
            new FakeOrderRepository(order),
            unitOfWork,
            new FakeBusinessContext(businessId));
    }

    private static ShipCommandHandler CreateShipHandler(
        Order order,
        BusinessId businessId,
        out FakeUnitOfWork unitOfWork)
    {
        unitOfWork = new FakeUnitOfWork();
        return new ShipCommandHandler(
            new FakeOrderRepository(order),
            unitOfWork,
            new FakeBusinessContext(businessId));
    }

    private static DeliverCommandHandler CreateDeliverHandler(
        Order order,
        BusinessId businessId,
        out FakeUnitOfWork unitOfWork)
    {
        unitOfWork = new FakeUnitOfWork();
        return new DeliverCommandHandler(
            new FakeOrderRepository(order),
            unitOfWork,
            new FakeBusinessContext(businessId));
    }

    private sealed class FakeBusinessContext(BusinessId businessId) : IBusinessContext
    {
        public BusinessId? BusinessId => businessId;
        public bool HasBusiness => true;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }

        public Task ExecuteInSerializableTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken = default)
            => operation(cancellationToken);
    }

    private sealed class FakeOrderRepository(Order order) : IOrderRepository
    {
        public Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken = default)
            => Task.FromResult<Order?>(order.Id == id ? order : null);

        public Task<Order?> GetByIdWithItemsAsync(OrderId id, CancellationToken cancellationToken = default)
            => Task.FromResult<Order?>(null);

        public Task<List<Order>> GetByCheckoutIdWithItemsAsync(Guid checkoutId, CancellationToken cancellationToken = default)
            => Task.FromResult(new List<Order>());

        public Task<List<Guid>> GetExpiredPendingOrderIdsAsync(
            DateTime createdBeforeUtc,
            CancellationToken cancellationToken = default)
        public Task<List<Guid>> GetExpiredPendingOrderIdsAsync(DateTime createdBeforeUtc, CancellationToken cancellationToken = default)
            => Task.FromResult(new List<Guid>());

        public Task<List<Order>> GetByUserIdAsync(UserId userId, CancellationToken cancellationToken = default)
            => Task.FromResult(new List<Order>());

        public Task AddAsync(Order order, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<List<Order>> GetByBusinessIdAsync(Guid businessId, CancellationToken cancellationToken = default)
            => Task.FromResult(new List<Order>());

        public Task<bool> HasActiveOrdersAsync(Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }
}

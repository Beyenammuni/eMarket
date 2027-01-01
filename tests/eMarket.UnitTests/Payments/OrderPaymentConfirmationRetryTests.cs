using System.Collections;
using System.Linq.Expressions;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using eMarket.Domain.Businesses;

namespace eMarket.UnitTests.Payments;

public sealed class OrderPaymentConfirmationRetryTests
{
    [Fact]
    public async Task RetryForSucceededPayment_RepairsMissingLedgerEntry_AndDoesNotDuplicateIt()
    {
        // Arrange
        var checkoutId = Guid.NewGuid();

        var address = DeliveryAddress.Create(
            "Test Customer", "+12025550101", "Test Street 10",
            "Test City", "Test District", "63000",
            "Test Neighborhood", "Test Street", "10", "2", null, null);

        Assert.True(address.IsSuccess);

        var details = BusinessMerchantDetails.Create(
            MerchantType.Personal, "Test Merchant", "test-identity",
            null, null, "merchant@example.test", "+12025550102",
            "Test Address", "Test City", "TR", "TEST-IBAN");

        Assert.True(details.IsSuccess);

        var businessResult = Business.Create(
            BusinessName.Create("Test Merchant"),
            BusinessType.Grocery,
            details.Value!,
            UserId.New());

        Assert.True(businessResult.IsSuccess);
        var business = businessResult.Value!;
        business.Approve();
        Assert.True(business.SetIyzicoSubMerchant("test-merchant-0", "SUCCESS").IsSuccess);
        Assert.True(business.SetPlatformCommissionRate(10m).IsSuccess);
        business.Activate();

        var orderResult = Order.Create(
            UserId.New(), business.Id, BranchId.New(),
            address.Value!, 0m, checkoutId);

        Assert.True(orderResult.IsSuccess);
        var order = orderResult.Value!;

        var price = Money.Create(100m, Currency.TRY);
        Assert.True(order.AddItem(
            ProductId.New(), "Test product",
            price, Money.Zero(Currency.TRY), price, 1).IsSuccess);

        var item = Assert.Single(order.Items);

        var paymentResult = Payment.Create(
            order.Id.Value, Money.Create(100m, Currency.TRY),
            PaymentMethod.Card, 10m);

        Assert.True(paymentResult.IsSuccess);
        var payment = paymentResult.Value!;

        Assert.True(payment.SetCheckoutSession(
            "retry-test-token", DateTime.UtcNow.AddMinutes(10)).IsSuccess);

        var snapshotLine = CommissionSnapshotLine.Create(
            order.Id.Value,
            business.Id.Value,
            item.Id,
            item.ProductId.Value,
            100m,
            10m,
            Currency.TRY);

        Assert.True(payment.SetCommissionSnapshot(new[] { snapshotLine }).IsSuccess);

        // Simulate a payment that succeeded previously, while its ledger write was lost.
        Assert.True(payment.MarkAsSucceeded(
            "iyzico", "provider-payment-123").IsSuccess);

        // The order is already paid. A retry must not attempt another state transition.
        Assert.True(order.MarkAsPaid().IsSuccess);
        Assert.Equal(OrderStatus.Paid, order.Status);

        var ledgerEntries = new List<PlatformRevenueLedgerEntry>();
        var ledgerSet = CreateAsyncDbSet(ledgerEntries);

        var context = new Mock<IBusinessDbContext>();
        context.Setup(x => x.PlatformRevenueLedgerEntries)
            .Returns(ledgerSet.Object);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(x => x.GetCheckoutResultAsync(
                "retry-test-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentCheckoutResult(
                true,
                "provider-payment-123",
                null,
                payment.Id.Value.ToString(),
                checkoutId.ToString(),
                "100.00",
                "100.00",
                "TRY")
            {
                VerificationStatus = PaymentVerificationStatus.Succeeded,
                FraudStatus = 1
            });

        var repository = new Mock<IOrderRepository>();
        var paymentOrderId = OrderId.Create(payment.OrderId!.Value);
        repository.Setup(x => x.GetByIdWithItemsAsync(
                paymentOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        repository.Setup(x => x.GetByCheckoutIdWithItemsAsync(
                checkoutId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Order> { order });

        var stockRelease = new OrderStockReleaseService(
            context.Object, unitOfWork.Object);

        var service = new OrderPaymentConfirmationService(
            repository.Object,
            gateway.Object,
            unitOfWork.Object,
            stockRelease,
            NullLogger<OrderPaymentConfirmationService>.Instance,
            context.Object);

        // Act: first retry repairs the missing ledger entry.
        var firstResult = await service.ConfirmAsync(
            payment, "retry-test-token");

        // Assert first retry.
        Assert.True(firstResult.IsSuccess);
        var firstEntry = Assert.Single(ledgerEntries);

        Assert.Equal(PlatformRevenueCategory.B2CMarketplaceCommission, firstEntry.Category);
        Assert.Equal(PlatformRevenueEntryKind.Recognition, firstEntry.Kind);
        Assert.Equal(10m, firstEntry.PlatformRevenueAmount);
        Assert.Equal(100m, firstEntry.GrossTransactionAmount);
        Assert.Equal(payment.Id.Value, firstEntry.SourceId);
        Assert.Equal("Payment", firstEntry.SourceType);
        Assert.Equal("TRY", firstEntry.Currency);
        Assert.Equal("provider-payment-123", firstEntry.ProviderReference);

        var expectedKey =
            $"B2C:PAYMENT:{payment.Id.Value:N}:ORDER:{order.Id.Value:N}";

        Assert.Equal(expectedKey, firstEntry.IdempotencyKey);

        // Act: second retry must recognize the existing idempotency key.
        var secondResult = await service.ConfirmAsync(
            payment, "retry-test-token");

        // Assert second retry.
        Assert.True(secondResult.IsSuccess);
        Assert.Single(ledgerEntries);

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(OrderStatus.Paid, order.Status);

        unitOfWork.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));

        gateway.Verify(
            x => x.GetCheckoutResultAsync(
                "retry-test-token", It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    private static Mock<DbSet<T>> CreateAsyncDbSet<T>(List<T> items)
        where T : class
    {
        var query = new TestAsyncEnumerable<T>(items);
        var mock = new Mock<DbSet<T>>();

        mock.As<IAsyncEnumerable<T>>()
            .Setup(x => x.GetAsyncEnumerator(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) => query.GetAsyncEnumerator(ct));

        mock.As<IQueryable<T>>().Setup(x => x.Provider)
            .Returns(query.Provider);
        mock.As<IQueryable<T>>().Setup(x => x.Expression)
            .Returns(query.Expression);
        mock.As<IQueryable<T>>().Setup(x => x.ElementType)
            .Returns(query.ElementType);
        mock.As<IQueryable<T>>().Setup(x => x.GetEnumerator())
            .Returns(() => query.GetEnumerator());

        mock.Setup(x => x.Add(It.IsAny<T>()))
            .Callback<T>(items.Add);

        return mock;
    }

    private sealed class TestAsyncEnumerable<T> : IOrderedQueryable<T>, IAsyncEnumerable<T>
    {
        private readonly IQueryable<T> _query;

        public TestAsyncEnumerable(IEnumerable<T> source)
        {
            _query = source.AsQueryable();
            Expression = _query.Expression;
            Provider = new TestAsyncQueryProvider<T>(_query.Provider);
        }

        public TestAsyncEnumerable(
            Expression expression,
            IQueryProvider provider)
        {
            Expression = expression;
            Provider = provider;
            _query = new EnumerableQuery<T>(expression);
        }

        public Type ElementType => typeof(T);
        public Expression Expression { get; }
        public IQueryProvider Provider { get; }

        public IEnumerator<T> GetEnumerator() =>
            _query.Provider.CreateQuery<T>(Expression).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(GetEnumerator());
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner)
        : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;

        public ValueTask<bool> MoveNextAsync() =>
            ValueTask.FromResult(inner.MoveNext());

        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity>(
        IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) =>
            new TestAsyncEnumerable<TEntity>(expression, this);

        public IQueryable<TElement> CreateQuery<TElement>(
            Expression expression) =>
            new TestAsyncEnumerable<TElement>(expression, this);

        public object? Execute(Expression expression) =>
            inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) =>
            inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(
            Expression expression,
            CancellationToken cancellationToken = default)
        {
            var result = inner.Execute(expression);
            var resultType = typeof(TResult).GetGenericArguments()[0];

            return (TResult)typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, new[] { result })!;
        }
    }
}

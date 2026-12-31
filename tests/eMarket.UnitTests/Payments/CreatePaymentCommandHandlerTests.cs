using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Commands.CreatePayment;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.AI.Retail;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.ValueObjects;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using FluentAssertions;

namespace eMarket.UnitTests.Payments;

public sealed class CreatePaymentCommandHandlerTests
{
    [Fact]
    public async Task SingleMerchant_PersistsOriginalAllocationBeforeDispatch()
    {
        var f = new Fixture();
        var result = await f.Run();
        Assert.True(result.IsSuccess);
        f.AssertSuccess();
        var line = Assert.Single(f.Snapshot());
        AssertLine(f, 0, line, 10m, 10m, 90m);
        Assert.Equal(100m, f.Payment.Amount.Amount);
        Assert.Equal(10m, f.Payment.PlatformCommissionAmount.Amount);
        Assert.Equal(90m, f.Payment.SellerAmount.Amount);
    }

    [Fact]
    public async Task MultiMerchant_PreservesIndependentAllocationsAndKeys()
    {
        var f = new Fixture(true);
        Assert.True((await f.Run()).IsSuccess);
        f.AssertSuccess();
        var lines = f.Snapshot();
        Assert.Equal(2, lines.Count);
        AssertLine(f, 0, Assert.Single(lines, x => x.OrderId == f.Orders[0].Id.Value), 10m, 10m, 90m);
        AssertLine(f, 1, Assert.Single(lines, x => x.OrderId == f.Orders[1].Id.Value), 20m, 20m, 80m);
        Assert.Equal(200m, f.Request.Amount);
        Assert.Equal(30m, f.Payment.PlatformCommissionAmount.Amount);
        Assert.Equal(170m, f.Payment.SellerAmount.Amount);
        Assert.Equal(f.Orders[0].CheckoutId, f.Request.CheckoutId);
    }

    [Fact]
    public async Task ChangedRateAfterSnapshot_PreservesOriginalSellerAmount()
    {
        var f = new Fixture();
        f.Users.BeforeReturn = () => Assert.True(f.Merchants[0].SetPlatformCommissionRate(25m).IsSuccess);
        Assert.True((await f.Run()).IsSuccess);
        f.AssertSuccess();
        Assert.Equal(25m, f.Merchants[0].PlatformCommissionRate);
        AssertLine(f, 0, Assert.Single(f.Snapshot()), 10m, 10m, 90m);
    }

    [Fact]
    public async Task AddedItemAfterSnapshot_RejectsAllocationBeforePersistence()
    {
        var f = new Fixture();
        f.Users.BeforeReturn = () => AddItem(f.Orders[0], 25m);
        var result = await f.Run();
        Assert.True(result.IsFailure);
        Assert.Equal("Payment.InvalidCommissionSnapshot", result.Error.Code);
        Assert.Equal(2, f.Orders[0].Items.Count);
        Assert.Null(f.Repository.Captured);
        Assert.Null(f.Gateway.Captured);
        Assert.Empty(f.Events);
        f.AssertNoRelease();
    }

    [Fact]
    public async Task LocalValidationFailed_LeavesPaymentPendingWithoutCompensation()
    {
        var f = new Fixture();
        f.Gateway.Response = new(false, null, null, "local validation")
        { CreationStatus = PaymentCreationStatus.LocalValidationFailed };
        var result = await f.Run();
        Assert.True(result.IsFailure);
        Assert.Equal("Payment.InvalidOrderBasket", result.Error.Code);
        f.Events.Should().Equal("Payment.Add", "Save", "Gateway.Create");
        Assert.Equal(PaymentStatus.Pending, f.Payment.Status);
        f.AssertNoSession();
        AssertLine(f, 0, Assert.Single(f.Snapshot()), 10m, 10m, 90m);
        f.AssertNoRelease();
    }

    [Fact]
    public async Task ConfirmationAllocation_UsesOriginalSnapshotNotCurrentMerchantRate()
    {
        var f = new Fixture();
        Assert.True((await f.Run()).IsSuccess);

        Assert.True(f.Merchants[0].SetPlatformCommissionRate(25m).IsSuccess);

        var result = eMarket.Application.Sales.Payments.Services
            .CommissionSnapshotOrderAllocation.Create(f.Payment, f.Orders);

        Assert.True(result.IsSuccess);
        var allocation = Assert.Single(result.Value!);
        Assert.Equal(f.Orders[0].Id, allocation.Order.Id);
        Assert.Equal(10m, allocation.Commission);
        Assert.Equal(25m, f.Merchants[0].PlatformCommissionRate);
    }

    private static void AssertLine(Fixture f, int index, CommissionSnapshotLine line,
        decimal rate, decimal commission, decimal seller)
    {
        AssertSnapshotLine(f, index, line, rate, commission, seller);
        var item = Assert.Single(f.Orders[index].Items);
        var mapped = Assert.Single(f.Request.Items, x => x.ProductId == item.ProductId.Value);
        Assert.Equal(100m, mapped.Price);
        Assert.Equal(1, mapped.Quantity);
        Assert.Equal(seller, mapped.OriginalSellerAmount);
        Assert.NotNull(mapped.Merchant);
        Assert.Equal($"test-merchant-{index}", mapped.Merchant!.SubMerchantKey);
        Assert.Equal(rate, mapped.Merchant.PlatformCommissionRate);
    }

    private static void AssertSnapshotLine(Fixture f, int index, CommissionSnapshotLine line,
        decimal rate, decimal commission, decimal seller)
    {
        var order = f.Orders[index];
        var item = Assert.Single(order.Items);
        Assert.Equal(order.Id.Value, line.OrderId);
        Assert.Equal(f.Merchants[index].Id.Value, line.BusinessId);
        Assert.Equal(item.Id, line.OrderItemId);
        Assert.Equal(item.ProductId.Value, line.ProviderBasketItemId);
        Assert.Equal(100m, line.GrossAmount);
        Assert.Equal(Currency.TRY, line.Currency);
        Assert.Equal(rate, line.OriginalCommissionRate);
        Assert.Equal(commission, line.CommissionAmount);
        Assert.Equal(seller, line.SellerAmount);

    }

    private static void AddItem(Order order, decimal amount)
    {
        var price = Money.Create(amount, Currency.TRY);
        Assert.True(order.AddItem(ProductId.New(), "Test product", price,
            Money.Zero(Currency.TRY), price, 1).IsSuccess);
    }

    private sealed class Fixture
    {
        public List<string> Events { get; } = new();
        public List<Order> Orders { get; } = new();
        public List<Business> Merchants { get; } = new();
        public PaymentRepository Repository { get; }
        public GatewayFake Gateway { get; }
        public UserRepository Users { get; }
        private readonly StrictContext _context = new();
        private readonly CreatePaymentCommandHandler _handler;
        public Payment Payment => Assert.IsType<Payment>(Repository.Captured);
        public PaymentGatewayRequest Request => Assert.IsType<PaymentGatewayRequest>(Gateway.Captured);

        public Fixture(bool multi = false)
        {
            var registration = User.Register(FullName.Create("Test", "Customer"),
                Email.Create("customer@example.test"), PhoneNumber.Create("+12025550101"));
            Assert.True(registration.IsSuccess);
            var user = registration.Value!;
            Assert.True(user.SetEncryptedIdentityNumber("test-encrypted-identity").IsSuccess);
            var address = DeliveryAddress.Create("Test Customer", "+12025550101", "Test Street 10",
                "Test City", "Test District", "63000", "Test Neighborhood", "Test Street", "10", "2", null, null);
            Assert.True(address.IsSuccess);
            var checkout = Guid.NewGuid();
            for (var i = 0; i < (multi ? 2 : 1); i++)
            {
                var details = BusinessMerchantDetails.Create(MerchantType.Personal, $"Test Merchant {i}",
                    "test-identity", null, null, "merchant@example.test", "+12025550102", "Test Address",
                    "Test City", "TR", "TEST-IBAN");
                Assert.True(details.IsSuccess);
                var created = Business.Create(BusinessName.Create($"Test Merchant {i}"), BusinessType.Grocery,
                    details.Value!, UserId.New());
                Assert.True(created.IsSuccess);
                var merchant = created.Value!;
                Assert.True(merchant.Approve().IsSuccess);
                Assert.True(merchant.SetIyzicoSubMerchant($"test-merchant-{i}", "SUCCESS").IsSuccess);
                Assert.True(merchant.SetPlatformCommissionRate(i == 0 ? 10m : 20m).IsSuccess);
                Assert.True(merchant.Activate().IsSuccess);
                Merchants.Add(merchant);
                var order = Order.Create(user.Id, merchant.Id, BranchId.New(), address.Value!, 0m, checkout);
                Assert.True(order.IsSuccess);
                AddItem(order.Value!, 100m);
                Orders.Add(order.Value!);
            }
            Repository = new PaymentRepository(Events, Orders[0].Id.Value);
            Gateway = new GatewayFake(Events);
            Users = new UserRepository(user);
            var uow = new UnitOfWork(Events, saveNumber =>
            {
                AssertOriginalSnapshot();
                if (saveNumber == 1)
                    AssertNoSession();
                else
                {
                    Assert.Equal(2, saveNumber);
                    Assert.Equal(PaymentCreationStatus.Succeeded, Gateway.Response.CreationStatus);
                    Assert.Equal(Gateway.Response.CheckoutToken, Payment.CheckoutToken);
                    Assert.True(Payment.CheckoutExpiresAt > DateTime.UtcNow);
                    Assert.Null(Payment.ProviderPaymentId);
                }
            });
            Gateway.BeforeResponse = () =>
            {
                AssertOriginalSnapshot();
                AssertNoSession();
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payments:AllowedReturnHosts:0"] = "checkout.example.test",
                ["Payments:OrderCallbackUrl"] = "https://api.example.test/callback"
            }).Build();
            _handler = new CreatePaymentCommandHandler(new OrderRepository(Orders), new BusinessRepository(Merchants),
                Repository, Gateway, uow, new CurrentUser(user), configuration, Users, new IdentityProtector(),
                new OrderStockReleaseService(_context, uow));
            AssertNoRelease();
        }

        public Task<eMarket.SharedKernel.Results.Result<CreatePaymentResponse>> Run() =>
            _handler.Handle(new CreatePaymentCommand(Orders[0].Id.Value, "https://checkout.example.test/return"), default);
        public IReadOnlyList<CommissionSnapshotLine> Snapshot()
        {
            var snapshot = Payment.GetCommissionSnapshot();
            Assert.True(snapshot.IsSuccess);
            return snapshot.Value!;
        }
        private void AssertOriginalSnapshot()
        {
            var lines = Snapshot();
            Assert.Equal(Orders.Count, lines.Count);
            AssertSnapshotLine(this, 0, Assert.Single(lines, x => x.OrderId == Orders[0].Id.Value), 10m, 10m, 90m);
            if (Orders.Count == 2)
                AssertSnapshotLine(this, 1, Assert.Single(lines, x => x.OrderId == Orders[1].Id.Value), 20m, 20m, 80m);
        }
        public void AssertNoSession()
        {
            Assert.Null(Payment.CheckoutToken);
            Assert.Null(Payment.CheckoutExpiresAt);
            Assert.Null(Payment.ProviderPaymentId);
        }
        public void AssertSuccess()
        {
            Events.Should().Equal("Payment.Add", "Save", "Gateway.Create", "Save");
            Assert.Equal(Payment.Id.Value, Request.PaymentId);
            Assert.Equal(Orders.Count, Request.Items.Count);
            Assert.Equal("TRY", Request.Currency);
            AssertNoRelease();
        }
        public void AssertNoRelease()
        {
            Assert.Equal(0, _context.TransactionCount);
            Assert.All(Orders, order =>
            {
                Assert.NotNull(order.BranchId);
                Assert.Equal(OrderStatus.PendingPayment, order.Status);
                Assert.False(order.StockReleased);
            });
        }
    }

    private static Exception Unexpected() => new InvalidOperationException("Unexpected fake dependency invocation.");

    private sealed class OrderRepository(List<Order> orders) : IOrderRepository
    {
        public Task<Order?> GetByIdWithItemsAsync(OrderId id, CancellationToken ct) => Task.FromResult<Order?>(orders.Single(x => x.Id == id));
        public Task<List<Order>> GetByCheckoutIdWithItemsAsync(Guid id, CancellationToken ct) => Task.FromResult(orders.Where(x => x.CheckoutId == id).ToList());
        public Task<Order?> GetByIdAsync(OrderId id, CancellationToken ct) => throw Unexpected();
        public Task<List<Guid>> GetExpiredPendingOrderIdsAsync(DateTime date, CancellationToken ct) => throw Unexpected();
        public Task<List<Order>> GetByUserIdAsync(UserId id, CancellationToken ct) => throw Unexpected();
        public Task AddAsync(Order order, CancellationToken ct) => throw Unexpected();
        public Task<List<Order>> GetByBusinessIdAsync(Guid id, CancellationToken ct) => throw Unexpected();
        public Task<bool> HasActiveOrdersAsync(Guid id, CancellationToken ct) => throw Unexpected();
    }
    private sealed class BusinessRepository(List<Business> merchants) : IBusinessRepository
    {
        public Task<Business?> GetByIdAsync(BusinessId id, CancellationToken ct) => Task.FromResult<Business?>(merchants.Single(x => x.Id == id));
        public Task<Business?> GetByNameAsync(BusinessName name, CancellationToken ct) => throw Unexpected();
        public Task<bool> ExistsAsync(BusinessName name, BusinessId? id, CancellationToken ct) => throw Unexpected();
        public Task AddAsync(Business business, CancellationToken ct) => throw Unexpected();
        public Task<List<Business>> GetAllAsync(CancellationToken ct) => throw Unexpected();
        public Task<Business?> GetWithMembersAsync(BusinessId id, CancellationToken ct) => throw Unexpected();
        public Task<bool> IsMemberAsync(BusinessId id, UserId user, CancellationToken ct) => throw Unexpected();
        public Task<BusinessMember?> GetMemberAsync(BusinessId id, UserId user, CancellationToken ct) => throw Unexpected();
        public Task<Business?> GetWithBranchesAsync(BusinessId id, CancellationToken ct) => throw Unexpected();
    }
    private sealed class PaymentRepository(List<string> events, Guid primaryId) : IPaymentRepository
    {
        public Payment? Captured { get; private set; }
        public Task<Payment?> GetByOrderIdAsync(Guid id, CancellationToken ct)
        { Assert.Equal(primaryId, id); return Task.FromResult<Payment?>(null); }
        public Task AddAsync(Payment payment, CancellationToken ct)
        { Assert.Null(Captured); Captured = payment; events.Add("Payment.Add"); return Task.CompletedTask; }
        public Task<Payment?> GetByIdAsync(PaymentId id, CancellationToken ct) => throw Unexpected();
        public Task<Payment?> GetBySubscriptionIdAsync(Guid id, CancellationToken ct) => throw Unexpected();
        public Task<Payment?> GetByProviderPaymentIdAsync(string id, CancellationToken ct) => throw Unexpected();
    }
    private sealed class GatewayFake(List<string> events) : IPaymentGateway
    {
        public Action? BeforeResponse { get; set; }
        public PaymentGatewayRequest? Captured { get; private set; }
        public PaymentGatewayResult Response { get; set; } = new(true, "https://checkout.example.test/session", null, null)
        { CreationStatus = PaymentCreationStatus.Succeeded, CheckoutToken = "test-token" };
        public Task<PaymentGatewayResult> CreatePaymentAsync(PaymentGatewayRequest request, CancellationToken ct)
        { Assert.Null(Captured); Captured = request; events.Add("Gateway.Create"); BeforeResponse?.Invoke(); return Task.FromResult(Response); }
        public Task<PaymentCheckoutResult> GetCheckoutResultAsync(string token, CancellationToken ct) => throw Unexpected();
        public Task<PaymentCheckoutResult> GetPaymentResultAsync(string id, string conversation, CancellationToken ct) => throw Unexpected();
        public Task<PaymentRefundGatewayResult> RefundPaymentAsync(string id, decimal amount, string conversation, string ip, CancellationToken ct) => throw Unexpected();
        public Task<PaymentRefundGatewayResult> RefundPaymentTransactionAsync(string id, decimal amount, string currency, string conversation, string ip, CancellationToken ct) => throw Unexpected();
    }
    private sealed class UnitOfWork(List<string> events, Action<int> onSave) : IUnitOfWork
    {
        private int _saveCount;
        public Task<int> SaveChangesAsync(CancellationToken ct)
        { events.Add("Save"); onSave(++_saveCount); return Task.FromResult(1); }
        public Task ExecuteInSerializableTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct) => throw Unexpected();
    }
    private sealed class CurrentUser(User user) : ICurrentUser
    {
        public UserId? UserId => user.Id;
        public string? Email => user.Email.Value;
        public BusinessId? BusinessId => null;
        public bool IsAuthenticated => true;
        public IReadOnlyCollection<string> Roles => new[] { "Customer" };
        public BusinessRole? BusinessRole => null;
        public bool IsInRole(string role) => Roles.Contains(role);
    }
    private sealed class UserRepository(User user) : IUserRepository
    {
        public Action? BeforeReturn { get; set; }
        public Task<User?> GetByIdAsync(UserId id, CancellationToken ct)
        { Assert.Equal(user.Id, id); BeforeReturn?.Invoke(); return Task.FromResult<User?>(user); }
        public Task<List<User>> ListAsync(CancellationToken ct) => throw Unexpected();
    }
    private sealed class IdentityProtector : ICustomerIdentityProtector
    {
        public string Protect(string plaintext) => throw Unexpected();
        public string Unprotect(string value) { Assert.Equal("test-encrypted-identity", value); return "00000000000"; }
    }
    private sealed class StrictContext : IBusinessDbContext
    {
        public int TransactionCount { get; private set; }
        public Task ExecuteInSerializableTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct)
        { TransactionCount++; throw Unexpected(); }
        public Task<int> SaveChangesAsync(CancellationToken ct) => throw Unexpected();
        public DbSet<Business> Businesses => throw Unexpected();
        public DbSet<MerchantDailyCloseout> MerchantDailyCloseouts => throw Unexpected();
        public DbSet<MerchantDailySalesObservation> MerchantDailySalesObservations => throw Unexpected();
        public DbSet<MerchantInventoryAvailabilityObservation> MerchantInventoryAvailabilityObservations => throw Unexpected();
        public DbSet<MerchantUnfulfilledDemandEvent> MerchantUnfulfilledDemandEvents => throw Unexpected();
        public DbSet<BusinessMember> BusinessMembers => throw Unexpected();
        public DbSet<Branch> Branches => throw Unexpected();
        public DbSet<BusinessMemberPermission> BusinessMemberPermissions => throw Unexpected();
        public DbSet<BranchInventory> BranchInventories => throw Unexpected();
        public DbSet<InventoryLot> InventoryLots => throw Unexpected();
        public DbSet<InventoryWriteOff> InventoryWriteOffs => throw Unexpected();
        public DbSet<OrderLotAllocation> OrderLotAllocations => throw Unexpected();
        public DbSet<Product> Products => throw Unexpected();
        public DbSet<ProducerSupplyOffer> ProducerSupplyOffers => throw Unexpected();
        public DbSet<ProducerSupplyOfferBranchCoverage> ProducerSupplyOfferBranchCoverages => throw Unexpected();
        public DbSet<SupplierPurchaseOrder> SupplierPurchaseOrders => throw Unexpected();
        public DbSet<SupplierPurchaseOrderReceipt> SupplierPurchaseOrderReceipts => throw Unexpected();
        public DbSet<SupplierPurchaseOrderEtaRevision> SupplierPurchaseOrderEtaRevisions => throw Unexpected();
        public DbSet<B2BCommissionPolicy> B2BCommissionPolicies => throw Unexpected();
        public DbSet<PlatformRevenueLedgerEntry> PlatformRevenueLedgerEntries => throw Unexpected();
        public DbSet<IyzicoSettlementBatch> IyzicoSettlementBatches => throw Unexpected();
        public DbSet<IyzicoSettlementLine> IyzicoSettlementLines => throw Unexpected();
        public DbSet<Order> Orders => throw Unexpected();
        public DbSet<Payment> Payments => throw Unexpected();
        public DbSet<PaymentRefund> PaymentRefunds => throw Unexpected();
        public DbSet<MarketplaceItemApproval> MarketplaceItemApprovals => throw Unexpected();
        public DbSet<BusinessActivityLog> BusinessActivityLogs => throw Unexpected();
        public DbSet<SellerPlan> SellerPlans => throw Unexpected();
        public DbSet<SellerPlanSubscription> SellerPlanSubscriptions => throw Unexpected();
        public DbSet<SellerPlanPayment> SellerPlanPayments => throw Unexpected();
        public DbSet<SellerPlanRefund> SellerPlanRefunds => throw Unexpected();
        public DbSet<SellerPlanFeature> SellerPlanFeatures => throw Unexpected();
    }
}

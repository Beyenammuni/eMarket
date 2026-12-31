using System.Net;
using System.Net.Http.Headers;
using eMarket.Api.Endpoints.Procurement;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace eMarket.IntegrationTests;

public sealed class B2BPaymentFailedCallbackHttpTests
{
    [Fact]
    public async Task Failed_callback_is_http_idempotent_for_duplicate_and_concurrent_delivery()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"PazoraB2BCallback_{Guid.NewGuid():N}";
        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await OpenWithRetryAsync(master);
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}];";
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var databaseBuilder = new SqlConnectionStringBuilder(masterBuilder.ConnectionString)
            {
                InitialCatalog = databaseName
            };
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .Options;

            Guid paymentId;
            const string checkoutToken = "h6-failed-callback-http-token";
            await using (var setupDb = new AppDbContext(options))
            {
                await setupDb.Database.MigrateAsync();
                await setupDb.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE [dbo].[SupplierPurchaseOrders] NOCHECK CONSTRAINT ALL;");
                var now = DateTime.UtcNow;
                var purchaseOrder = SupplierPurchaseOrder.Submit(
                    BusinessId.New(),
                    BranchId.New(),
                    BusinessId.New(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    ProductId.New(),
                    orderedUnits: 5,
                    unitPrice: 25m,
                    currency: "TRY",
                    commissionRate: 5m,
                    nowUtc: now);
                purchaseOrder.Accept(now.AddSeconds(1));
                purchaseOrder.RecordReceipt(5, now.AddSeconds(2));
                setupDb.SupplierPurchaseOrders.Add(purchaseOrder);

                var created = Payment.CreateForPurchaseOrder(
                    purchaseOrder.Id,
                    Money.Create(125m, Currency.TRY),
                    PaymentMethod.Card,
                    5m);
                Assert.True(created.IsSuccess);
                var payment = created.Value!;
                Assert.True(payment.SetCheckoutSession(
                    checkoutToken, DateTime.UtcNow.AddMinutes(20)).IsSuccess);
                setupDb.Payments.Add(payment);
                await setupDb.SaveChangesAsync();
                paymentId = payment.Id.Value;
            }

            var gateway = new FailedCheckoutGateway(waitForTwoVerifications: true);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Testing"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payments:B2BPurchaseOrderReturnUrl"] = "https://merchant.example.test/payment-result"
            });
            builder.Services.AddDbContext<AppDbContext>(db => db.UseSqlServer(databaseBuilder.ConnectionString));
            builder.Services.AddScoped<IBusinessDbContext>(sp => sp.GetRequiredService<AppDbContext>());
            builder.Services.AddSingleton<IPaymentGateway>(gateway);

            var app = builder.Build();
            app.MapB2BPurchaseOrderPaymentCallbackEndpoint();
            await app.StartAsync();

            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri(app.Urls.Single())
            };

            try
            {
                var first = SendFailedCallbackAsync(client, paymentId, checkoutToken);
                var second = SendFailedCallbackAsync(client, paymentId, checkoutToken);
                var responses = await Task.WhenAll(first, second);

                Assert.All(responses, response =>
                    Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
                Assert.All(responses, response =>
                    Assert.Contains("paymentStatus=failed", response.Headers.Location!.ToString()));

                var duplicate = await SendFailedCallbackAsync(client, paymentId, checkoutToken);
                Assert.Equal(HttpStatusCode.Redirect, duplicate.StatusCode);
                Assert.Contains("paymentStatus=failed", duplicate.Headers.Location!.ToString());
                Assert.Equal(2, gateway.VerificationCalls);

                await using var verifyDb = new AppDbContext(options);
                var persisted = await verifyDb.Payments
                    .SingleAsync(x => x.Id == PaymentId.Create(paymentId));
                Assert.Equal(PaymentStatus.Failed, persisted.Status);
            }
            finally
            {
                await app.DisposeAsync();
            }
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"""
                IF DB_ID(N'{databaseName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{databaseName}];
                END
                """;
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task<HttpResponseMessage> SendFailedCallbackAsync(
        HttpClient client,
        Guid paymentId,
        string checkoutToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["token"] = checkoutToken
        });
        return await client.PostAsync(
            $"/api/payments/b2b-purchase-orders/checkout-callback?paymentId={paymentId}",
            content);
    }

    private static async Task OpenWithRetryAsync(SqlConnection connection)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await connection.OpenAsync();
                return;
            }
            catch (SqlException) when (attempt < 10)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private sealed class FailedCheckoutGateway(bool waitForTwoVerifications) : IPaymentGateway
    {
        private int _verificationCalls;
        private readonly TaskCompletionSource _bothVerifications =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int VerificationCalls => Volatile.Read(ref _verificationCalls);

        public Task<PaymentGatewayResult> CreatePaymentAsync(
            PaymentGatewayRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Checkout creation is not part of this callback test.");

        public async Task<PaymentCheckoutResult> GetCheckoutResultAsync(
            string token,
            CancellationToken cancellationToken = default)
        {
            var call = Interlocked.Increment(ref _verificationCalls);
            if (waitForTwoVerifications && call <= 2)
            {
                if (call == 2)
                    _bothVerifications.TrySetResult();
                await _bothVerifications.Task.WaitAsync(cancellationToken);
            }

            return new PaymentCheckoutResult(
                false, null, "Provider confirmed failure.", null, null, null, null, null)
            {
                VerificationStatus = PaymentVerificationStatus.Failed
            };
        }

        public Task<PaymentCheckoutResult> GetPaymentResultAsync(
            string providerPaymentId,
            string paymentConversationId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentRefundGatewayResult> RefundPaymentAsync(
            string providerPaymentId,
            decimal amount,
            string conversationId,
            string ipAddress,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaymentRefundGatewayResult> RefundPaymentTransactionAsync(
            string paymentTransactionId,
            decimal amount,
            string currency,
            string conversationId,
            string ipAddress,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

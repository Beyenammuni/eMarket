using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses;
using eMarket.Domain.Identity;
using eMarket.Infrastructure.Payments.Iyzico;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace eMarket.IntegrationTests;

public sealed partial class BackendSqlTests
{
    private sealed class Provider(bool loseResponse) : IIyzicoSubMerchantService
    {
        public int Creates;
        public int Lookups;
        public Task<SubMerchantProvisioningResult> CreateAsync(Guid businessId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Creates);
            if (loseResponse) throw new TimeoutException();
            return Task.FromResult(new SubMerchantProvisioningResult(true,"mock-key","success",null));
        }

        public Task<SubMerchantProvisioningResult> RetrieveAsync(Guid businessId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Lookups);
            return Task.FromResult(new SubMerchantProvisioningResult(true,"mock-key","success",null));
        }

        public Task<SubMerchantProvisioningResult> UpdatePersonalSubMerchantAsync(Guid businessId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Provisioning_SurvivesRestart_CompetingWorkersAndLostResponse(bool loseResponse)
    {
        var owner = Account(loseResponse ? "lateowner" : "earlyowner",
            loseResponse ? "+905000000105" : "+905000000106");
        var shop = Store(owner,loseResponse ? "Late Shop" : "Early Shop");
        Assert.True(shop.Approve().IsSuccess);
        await using (var db = database.Open())
        {
            db.AddRange(owner,shop);
            var queue = new SubMerchantProvisioningQueue(db);
            await queue.QueueAsync(shop.Id.Value);
            await queue.QueueAsync(shop.Id.Value);
            await db.SaveChangesAsync();
        }
        var gateway = new Provider(loseResponse);
        async Task Poll()
        {
            var services = new ServiceCollection();
            services.AddScoped(_ => database.Open());
            services.AddSingleton<IIyzicoSubMerchantService>(gateway);
            await using var host = services.BuildServiceProvider();
            var worker = new SubMerchantProvisioningWorker(host.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<SubMerchantProvisioningWorker>.Instance);
            await worker.ProcessNextAsync(default);
        }
        await Task.WhenAll(Poll(),Poll());
        await using var check = database.Open();
        if (loseResponse)
        {
            var retry = await check.Set<ProvisioningJob>().SingleAsync(x=>x.BusinessId == shop.Id.Value);
            Assert.Equal("TimeoutException", retry.LastFailure);
            Assert.NotNull(retry.NextAttemptUtc);
            retry.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);
            await check.SaveChangesAsync();
            check.ChangeTracker.Clear();
            await Poll();
        }
        await Poll();
        Assert.Equal(1,gateway.Creates);
        Assert.Equal(loseResponse ? 1 : 0,gateway.Lookups);
        var done = await check.Set<ProvisioningJob>().SingleAsync(x=>x.BusinessId == shop.Id.Value);
        Assert.Null(done.NextAttemptUtc);
        Assert.Null(done.LastFailure);
        var saved = await check.Businesses.SingleAsync(x=>x.Id == shop.Id);
        Assert.Equal(BusinessStatus.Active,saved.Status);
        Assert.Equal("mock-key",saved.IyzicoSubMerchantKey);
        Assert.Equal(1,await check.UserRoleAssignments.CountAsync(x=>x.UserId == owner.Id && x.RoleId == UserRole.Seller.Id));
    }
}

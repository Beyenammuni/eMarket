using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed partial class BackendSqlTests
{
    [Fact]
    public async Task AllocationsReloadAndSqlRejectsCrossPaymentDuplicateReservationsAndExcess()
    {
        await using var db = database.Open();
        var (_, payment, _, _) = await SeedCheckoutAsync(db, "allocationowner", "+905000000731", true);
        var (_, legacy, _, _) = await SeedCheckoutAsync(db, "allocationlegacy", "+905000000732", false);
        var old = PaymentRefund.CreatePending(legacy.Id.Value, 5m, 0.50m, "TRY", "old-attempt", DateTime.UtcNow);
        db.PaymentRefunds.Add(old);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var loaded = await db.Payments.SingleAsync(x => x.Id == payment.Id);
        var allocation = Assert.Single(loaded.Allocations);
        Assert.Equal(Assert.Single(payment.Allocations).Id, allocation.Id);
        Assert.True(allocation.Matches(loaded.Id, Assert.Single(loaded.GetCommissionSnapshot().Value!)));
        var unlinked = await db.PaymentRefunds.SingleAsync(x => x.Id == old.Id);
        Assert.Null(unlinked.AllocationId);
        Assert.Null(unlinked.RequestFingerprint);
        Assert.Null(unlinked.FingerprintVersion);

        PaymentRefund Attempt(decimal amount, decimal commission) => PaymentRefund.Reserve(allocation,
            amount, commission, Guid.NewGuid().ToString("N"), DateTime.UtcNow, "test-allocationowner");

        async Task<int> Reject(object entity)
        {
            await using var other = database.Open();
            other.Add(entity);
            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync());
            return Assert.IsType<SqlException>(failure.InnerException).Number;
        }

        var wrong = Attempt(1m, 0.10m);
        typeof(PaymentRefund).GetProperty(nameof(PaymentRefund.PaymentId))!.SetValue(wrong, legacy.Id);
        Assert.Equal(547, await Reject(wrong));
        var first = Attempt(60m, 6m);
        db.PaymentRefunds.Add(first);
        await db.SaveChangesAsync();
        Assert.Contains(await Reject(Attempt(10m, 1m)), new[] { 2601, 2627 });
        first.MarkSucceeded("provider-ref", DateTime.UtcNow);
        await db.SaveChangesAsync();
        Assert.Equal(51003, await Reject(Attempt(41m, 4m)));
        Assert.Equal(51003, await Reject(Attempt(40m, 4.01m)));

        var original = PlatformRevenueLedgerEntry.Recognize(PlatformRevenueCategory.B2CMarketplaceCommission,
            "Payment", payment.Id.Value, allocation.BusinessId, 100m, 10m, "TRY", "storage-recognition",
            "iyzico", "fixture", DateTime.UtcNow);
        PlatformRevenueLedgerEntry Reverse() => PlatformRevenueLedgerEntry.Reverse(original, 60m, 6m,
            Guid.NewGuid().ToString("N"), "provider-ref", DateTime.UtcNow, first.Id);
        db.PlatformRevenueLedgerEntries.Add(original);
        await db.SaveChangesAsync();
        db.PlatformRevenueLedgerEntries.Add(Reverse());
        await db.SaveChangesAsync();
        Assert.Contains(await Reject(Reverse()), new[] { 2601, 2627 });
    }

    [Fact]
    public async Task ConcurrentReservationsHaveOnlyOneWinner()
    {
        await using var db = database.Open();
        var (_, payment, _, _) = await SeedCheckoutAsync(db, "allocationrace", "+905000000733", true);
        var allocation = Assert.Single(payment.Allocations);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> TryInsert()
        {
            await using var writer = database.Open();
            writer.PaymentRefunds.Add(PaymentRefund.Reserve(allocation, 70m, 7m,
                Guid.NewGuid().ToString("N"), DateTime.UtcNow, "test-allocationrace"));
            await start.Task;
            try
            {
                await writer.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
            {
                return false;
            }
        }
        var writers = new[] { TryInsert(), TryInsert() };
        start.SetResult();
        Assert.Single(await Task.WhenAll(writers), success => success);
        Assert.Equal(1, await db.PaymentRefunds.CountAsync(r => r.AllocationId == allocation.Id));
    }
}

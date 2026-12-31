using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;
using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.IntegrationTests;

public sealed class FinancialStorageTests
{
    [Fact]
    public void SqlServerModelAndMigrationAgreeWithoutOpeningAConnection()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer().Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        const string before = "20261229210000_AddCommissionSnapshot";
        const string after = "20261231131300_AddFinancialStorageIntegrity";
        var up = migrator.GenerateScript(before, after);
        Assert.Contains("FOREIGN KEY ([PaymentId], [AllocationId])", up);
        Assert.Contains("WHERE [AllocationId] IS NOT NULL AND [Status] = 1", up);
        Assert.Contains("WHERE [PaymentRefundId] IS NOT NULL", up);
        Assert.Contains("CREATE TRIGGER [TR_PaymentRefunds_Capacity]", up);
        var down = migrator.GenerateScript(after, before);
        Assert.Contains("DROP TRIGGER [TR_PaymentRefunds_Capacity]", down);
        Assert.Contains("DROP TABLE [PaymentAllocations]", down);
    }

    [Fact]
    public void SnapshotProjectsDistinctOrderItemsAndDeliveryEvenWhenProductRepeats()
    {
        var order = Guid.NewGuid();
        var business = Guid.NewGuid();
        var product = Guid.NewGuid();
        var payment = Payment.Create(order, Money.Create(30m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        CommissionSnapshotLine Line(Guid? item) => CommissionSnapshotLine.Create(order, business,
            item, item.HasValue ? product : order, 10m, 10m, Currency.TRY);
        var lines = new[] { Line(Guid.NewGuid()), Line(Guid.NewGuid()), Line(null) };
        Assert.True(payment.SetCommissionSnapshot(lines).IsSuccess);
        Assert.Equal(3, payment.Allocations.Select(a => a.Id).Distinct().Count());
        foreach (var line in payment.GetCommissionSnapshot().Value!)
            Assert.Single(payment.Allocations, a => a.Matches(payment.Id, line));
        Assert.True(payment.SetCommissionSnapshot(lines).IsFailure);
        Assert.Equal(3, payment.Allocations.Count);
    }
}

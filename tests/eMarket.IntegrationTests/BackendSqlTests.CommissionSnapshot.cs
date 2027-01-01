using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed partial class BackendSqlTests
{
    [Fact]
    public async Task CommissionSnapshot_PersistsWithPayment_AndDuplicateOrderCannotReplaceIt()
    {
        await using var db = database.Open();
        var order = Guid.NewGuid();
        var line = CommissionSnapshotLine.Create(order, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100m, 10m, Currency.TRY);
        var payment = Payment.Create(order, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        await using var competing = database.Open();
        var duplicate = Payment.Create(order, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 20m).Value!;
        var changed = CommissionSnapshotLine.Create(order, line.BusinessId, line.OrderItemId, line.ProviderBasketItemId, 100m, 20m, Currency.TRY);
        Assert.True(duplicate.SetCommissionSnapshot(new[] { changed }).IsSuccess);
        competing.Payments.Add(duplicate);
        await Assert.ThrowsAsync<DbUpdateException>(() => competing.SaveChangesAsync());
        await using var read = database.Open();
        var persisted = await read.Payments.SingleAsync(x => x.OrderId == order);
        var snapshot = persisted.GetCommissionSnapshot();
        Assert.True(snapshot.IsSuccess);
        Assert.Equal(line, Assert.Single(snapshot.Value!));
        Assert.NotNull(persisted.CommissionSnapshotCreatedAtUtc);
        Assert.Equal(10m, persisted.PlatformCommissionAmount.Amount);
    }
}

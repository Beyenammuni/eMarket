using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Payments;

public sealed class PaymentConfiguration
    : IEntityTypeConfiguration<Payment>
{
    public void Configure(
        EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(x => x.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => PaymentId.Create(value))
            .ValueGeneratedNever();

        builder.Property(x => x.OrderId)
     .IsRequired(false);

        builder.HasIndex(x => x.OrderId)
            .IsUnique();

        builder.Property(x => x.SubscriptionId)
    .IsRequired(false);

        builder.Property(x => x.PurchaseOrderId).IsRequired(false);
        builder.HasIndex(x => x.PurchaseOrderId);
        builder.HasOne<SupplierPurchaseOrder>().WithMany()
            .HasForeignKey(x => x.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.SubscriptionId);

        builder.Property(x => x.Status)
            .IsConcurrencyToken()
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.Method)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.PlatformCommissionRate)
            .HasPrecision(5, 2)
            .IsRequired();

        builder.Property(x => x.Provider)
            .HasMaxLength(50);

        builder.Property(x => x.ProviderPaymentId)
            .HasMaxLength(200);

        builder.Property(x => x.CommissionSnapshotJson)
            .HasColumnType("nvarchar(max)");
        builder.Property(x => x.CommissionSnapshotCreatedAtUtc);

        builder.Property(x => x.ProviderTransactionsJson)
            .HasColumnType("nvarchar(max)");

        builder.Property(x => x.CheckoutToken)
    .HasMaxLength(200);

        builder.Property(x => x.CheckoutExpiresAt);

        builder.OwnsOne(
            x => x.Amount,
            money =>
            {
                money.Property(x => x.Amount)
                    .HasColumnName("Amount")
                    .HasPrecision(18, 2)
                    .IsRequired();

                money.Property(x => x.Currency)
                    .HasColumnName("Currency")
                    .HasConversion<int>()
                    .IsRequired();
            });

        builder.OwnsOne(
            x => x.PlatformCommissionAmount,
            money =>
            {
                money.Property(x => x.Amount)
                    .HasColumnName("PlatformCommissionAmount")
                    .HasPrecision(18, 2)
                    .IsRequired();

                money.Property(x => x.Currency)
                    .HasColumnName("PlatformCommissionCurrency")
                    .HasConversion<int>()
                    .IsRequired();
            });

        builder.OwnsOne(
            x => x.SellerAmount,
            money =>
            {
                money.Property(x => x.Amount)
                    .HasColumnName("SellerAmount")
                    .HasPrecision(18, 2)
                    .IsRequired();

                money.Property(x => x.Currency)
                    .HasColumnName("SellerCurrency")
                    .HasConversion<int>()
                    .IsRequired();
            });

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.UpdatedAt);

        builder.Ignore(x => x.DomainEvents);
    }
}


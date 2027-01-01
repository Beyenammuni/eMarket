using eMarket.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Payment;

public sealed class PaymentRefundConfiguration : IEntityTypeConfiguration<PaymentRefund>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> builder)
    {
        builder.ToTable("PaymentRefunds", table =>
        {
            table.HasTrigger("TR_PaymentRefunds_Capacity");
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint("CK_PaymentRefunds_Allocation",
                "([AllocationId] IS NULL AND [FingerprintVersion] IS NULL AND [RequestFingerprint] IS NULL) OR " +
                "([AllocationId] IS NOT NULL AND [FingerprintVersion] IS NOT NULL AND [FingerprintVersion] = 1 AND " +
                "[RequestFingerprint] IS NOT NULL AND LEN([RequestFingerprint]) = 64 AND [Status] IN (1,2,3))");
            table.HasCheckConstraint("CK_PaymentRefunds_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_PaymentRefunds_CommissionReversal", "[PlatformCommissionReversalAmount] >= 0 AND [PlatformCommissionReversalAmount] <= [Amount]");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.PaymentId)
            .HasConversion(id => id.Value, value => PaymentId.Create(value))
            .IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.PlatformCommissionReversalAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.ProviderReference).HasMaxLength(200);
        builder.Property(x => x.ProviderTransactionId).HasMaxLength(100);
        builder.Property(x => x.ErrorCode).HasMaxLength(100);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CompletedAtUtc);

        builder.HasOne<eMarket.Domain.Payments.Payment>().WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.RequestFingerprint).HasMaxLength(64).IsUnicode(false);
        builder.HasOne<PaymentAllocation>().WithMany()
            .HasForeignKey(x => new { x.PaymentId, x.AllocationId })
            .HasPrincipalKey(x => new { x.PaymentId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PaymentId, x.AllocationId });
        builder.HasIndex(x => x.AllocationId).IsUnique()
            .HasFilter("[AllocationId] IS NOT NULL AND [Status] = 1");
        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.PaymentId, x.Status });
    }
}

using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Revenue;

public sealed class PlatformRevenueLedgerEntryConfiguration
    : IEntityTypeConfiguration<PlatformRevenueLedgerEntry>
{
    public void Configure(EntityTypeBuilder<PlatformRevenueLedgerEntry> builder)
    {
        builder.ToTable("PlatformRevenueLedgerEntries", table =>
        {
            table.HasCheckConstraint("CK_PlatformRevenueLedger_Refund",
                "[PaymentRefundId] IS NULL OR ([Kind] = 2 AND [OriginalEntryId] IS NOT NULL)");
            table.HasCheckConstraint("CK_PlatformRevenueLedger_Gross", "[GrossTransactionAmount] > 0");
            table.HasCheckConstraint("CK_PlatformRevenueLedger_Revenue", "[PlatformRevenueAmount] > 0 AND [PlatformRevenueAmount] <= [GrossTransactionAmount]");
        });

        builder.HasOne<eMarket.Domain.Payments.PaymentRefund>().WithMany()
            .HasForeignKey(x => x.PaymentRefundId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.PaymentRefundId).IsUnique().HasFilter("[PaymentRefundId] IS NOT NULL");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Category).HasConversion<int>().IsRequired();
        builder.Property(x => x.Kind).HasConversion<int>().IsRequired();
        builder.Property(x => x.SourceType).HasMaxLength(50).IsRequired();
        builder.Property(x => x.SourceId).IsRequired();
        builder.Property(x => x.BusinessId);
        builder.Property(x => x.GrossTransactionAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.PlatformRevenueAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Provider).HasMaxLength(50);
        builder.Property(x => x.ProviderReference).HasMaxLength(200);
        builder.Property(x => x.OriginalEntryId);
        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.Category, x.Currency, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.SourceType, x.SourceId });
        builder.HasIndex(x => x.OriginalEntryId);
    }
}

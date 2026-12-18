using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Revenue;

public sealed class IyzicoSettlementBatchConfiguration : IEntityTypeConfiguration<IyzicoSettlementBatch>
{
    public void Configure(EntityTypeBuilder<IyzicoSettlementBatch> builder)
    {
        builder.ToTable("IyzicoSettlementBatches", table =>
        {
            table.HasCheckConstraint("CK_IyzicoSettlementBatches_RowCounts",
                "[RowCount] >= 0 AND [MatchedCount] >= 0 AND [UnmatchedCount] >= 0 AND [DiscrepancyCount] >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.FileSha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.NetAmount).HasPrecision(18, 2);
        builder.Property(x => x.TotalMerchantPayoutAmount).HasPrecision(18, 2);
        builder.Property(x => x.SettlementReferenceCode).HasMaxLength(120);
        builder.Property(x => x.BankReferenceCode).HasMaxLength(120);
        builder.Property(x => x.BankName).HasMaxLength(150);
        builder.Property(x => x.RowCount).IsRequired();
        builder.Property(x => x.MatchedCount).IsRequired();
        builder.Property(x => x.UnmatchedCount).IsRequired();
        builder.Property(x => x.DiscrepancyCount).IsRequired();
        builder.Property(x => x.ProviderReconciliationStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.BankReconciliationStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.BankStatementReference).HasMaxLength(120);
        builder.Property(x => x.BankStatementAmount).HasPrecision(18, 2);
        builder.Property(x => x.BankStatementCurrency).HasMaxLength(3);
        builder.Property(x => x.ImportedByUserId).IsRequired();
        builder.Property(x => x.ImportedAtUtc).IsRequired();

        builder.HasIndex(x => x.FileSha256).IsUnique();
        builder.HasIndex(x => x.BankReferenceCode);
        builder.HasIndex(x => x.ImportedAtUtc);
    }
}

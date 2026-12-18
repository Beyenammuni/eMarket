using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Revenue;

public sealed class IyzicoSettlementLineConfiguration : IEntityTypeConfiguration<IyzicoSettlementLine>
{
    public void Configure(EntityTypeBuilder<IyzicoSettlementLine> builder)
    {
        builder.ToTable("IyzicoSettlementLines", table =>
        {
            table.HasCheckConstraint("CK_IyzicoSettlementLines_RowNumber", "[RowNumber] > 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.TransactionType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.TransactionStatus).HasMaxLength(40);
        builder.Property(x => x.PaymentTransactionId).HasMaxLength(100);
        builder.Property(x => x.ProviderPaymentId).HasMaxLength(100);
        builder.Property(x => x.ConversationId).HasMaxLength(120);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Price).HasPrecision(18, 2);
        builder.Property(x => x.PaidPrice).HasPrecision(18, 2);
        builder.Property(x => x.IyzicoCommissionFee).HasPrecision(18, 2);
        builder.Property(x => x.SettlementAmount).HasPrecision(18, 2);
        builder.Property(x => x.SubMerchantPayout).HasPrecision(18, 2);
        builder.Property(x => x.SettlementReferenceCode).HasMaxLength(120);
        builder.Property(x => x.MatchStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.ExpectedAmount).HasPrecision(18, 2);
        builder.Property(x => x.DifferenceAmount).HasPrecision(18, 2);
        builder.Property(x => x.MatchNote).HasMaxLength(500);

        builder.HasOne<IyzicoSettlementBatch>()
            .WithMany()
            .HasForeignKey(x => x.BatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.BatchId, x.RowNumber }).IsUnique();
        builder.HasIndex(x => x.PaymentTransactionId);
        builder.HasIndex(x => x.ConversationId);
        builder.HasIndex(x => x.MatchedPaymentId);
        builder.HasIndex(x => x.MatchedSellerPlanPaymentId);
    }
}

using eMarket.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Payments;

public sealed class MarketplaceItemApprovalConfiguration
    : IEntityTypeConfiguration<MarketplaceItemApproval>
{
    public void Configure(EntityTypeBuilder<MarketplaceItemApproval> builder)
    {
        builder.ToTable("MarketplaceItemApprovals", table =>
        {
            table.HasCheckConstraint(
                "CK_MarketplaceItemApprovals_AttemptCount",
                "[AttemptCount] >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.PaymentId)
            .HasConversion(id => id.Value, value => PaymentId.Create(value))
            .IsRequired();
        builder.Property(x => x.ItemId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PaymentTransactionId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ConversationId).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.AttemptCount).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired().IsConcurrencyToken();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        // The provider transaction ID is the cross-request idempotency boundary.
        builder.HasIndex(x => x.PaymentTransactionId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        builder.Property(x => x.CompletedAtUtc);
        builder.Property(x => x.ReconciledAtUtc);
        builder.Property(x => x.ReconciledByUserId);
        builder.Property(x => x.ReconciliationReference).HasMaxLength(200);
        builder.Property(x => x.ReconciliationNote).HasMaxLength(1000);
    }
}

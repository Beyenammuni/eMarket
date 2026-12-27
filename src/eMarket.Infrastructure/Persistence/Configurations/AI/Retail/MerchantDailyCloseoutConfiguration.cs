using eMarket.Domain.AI.Retail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.AI.Retail;

public sealed class MerchantDailyCloseoutConfiguration : IEntityTypeConfiguration<MerchantDailyCloseout>
{
    public void Configure(EntityTypeBuilder<MerchantDailyCloseout> builder)
    {
        builder.ToTable("MerchantDailyCloseouts", table =>
        {
            table.HasCheckConstraint("CK_MerchantDailyCloseouts_ReconciliationStatus",
                "[ReconciliationStatus] IN ('Reconciled','Pending','Exception')");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BusinessId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.BusinessDate).HasColumnType("date").IsRequired();
        builder.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(30).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ClosedByUserId);
        builder.Property(x => x.ClosedAtUtc).IsRequired();
        builder.Property(x => x.ReconciliationStatus).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ExternalReference).HasMaxLength(200);
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.BusinessDate }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.ClosedAtUtc });
    }
}

using eMarket.Domain.AI.Retail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.AI.Retail;

public sealed class MerchantDailySalesObservationConfiguration : IEntityTypeConfiguration<MerchantDailySalesObservation>
{
    public void Configure(EntityTypeBuilder<MerchantDailySalesObservation> builder)
    {
        builder.ToTable("MerchantDailySalesObservations", table =>
        {
            table.HasCheckConstraint("CK_MerchantDailySalesObservations_Units",
                "[UnitsSold] >= 0 AND [ReturnedUnits] >= 0 AND [CancelledUnits] >= 0 AND [ReturnedUnits] <= [UnitsSold]");
            table.HasCheckConstraint("CK_MerchantDailySalesObservations_Revenue",
                "[GrossRevenue] >= 0 AND [NetRevenue] >= 0 AND [DiscountAmount] >= 0 AND [NetRevenue] <= [GrossRevenue]");
            table.HasCheckConstraint("CK_MerchantDailySalesObservations_ExplicitZero",
                "([IsComplete] = 0 OR [CloseoutId] IS NOT NULL) AND ([IsExplicitZeroSales] = 0 OR ([IsComplete] = 1 AND [UnitsSold] = 0 AND [ReturnedUnits] = 0 AND [CancelledUnits] = 0 AND [GrossRevenue] = 0 AND [NetRevenue] = 0 AND [DiscountAmount] = 0 AND [CloseoutId] IS NOT NULL))");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BusinessId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.BusinessDate).HasColumnType("date").IsRequired();
        builder.Property(x => x.UnitsSold).IsRequired();
        builder.Property(x => x.ReturnedUnits).IsRequired();
        builder.Property(x => x.CancelledUnits).IsRequired();
        builder.Property(x => x.GrossRevenue).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.NetRevenue).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IsComplete).IsRequired();
        builder.Property(x => x.IsExplicitZeroSales).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SourceRecordKey).HasMaxLength(180).IsRequired();
        builder.Property(x => x.ObservedAtUtc).IsRequired();
        builder.Property(x => x.CloseoutId);
        builder.HasOne<MerchantDailyCloseout>().WithMany().HasForeignKey(x => x.CloseoutId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BusinessId, x.SourceRecordKey }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.ProductId, x.BusinessDate })
            .IsUnique().HasFilter("[VariantId] IS NULL");
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.ProductId, x.VariantId, x.BusinessDate })
            .IsUnique().HasFilter("[VariantId] IS NOT NULL");
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.BusinessDate, x.IsComplete });
    }
}

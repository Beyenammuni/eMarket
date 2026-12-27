using eMarket.Domain.AI.Retail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.AI.Retail;

public sealed class MerchantUnfulfilledDemandEventConfiguration : IEntityTypeConfiguration<MerchantUnfulfilledDemandEvent>
{
    public void Configure(EntityTypeBuilder<MerchantUnfulfilledDemandEvent> builder)
    {
        builder.ToTable("MerchantUnfulfilledDemandEvents", table =>
        {
            table.HasCheckConstraint("CK_MerchantUnfulfilledDemandEvents_Units",
                "[RequestedUnits] > 0 AND [FulfilledUnits] >= 0 AND [UnavailableUnits] >= 0 AND [FulfilledUnits] <= [RequestedUnits] AND [UnavailableUnits] = [RequestedUnits] - [FulfilledUnits]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BusinessId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.OccurredAtUtc).IsRequired();
        builder.Property(x => x.RequestedUnits).IsRequired();
        builder.Property(x => x.FulfilledUnits).IsRequired();
        builder.Property(x => x.UnavailableUnits).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SourceEventKey).HasMaxLength(180).IsRequired();
        builder.HasIndex(x => new { x.BusinessId, x.SourceEventKey }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.ProductId, x.VariantId, x.OccurredAtUtc });
    }
}

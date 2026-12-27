using eMarket.Domain.AI.Retail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.AI.Retail;

public sealed class MerchantInventoryAvailabilityObservationConfiguration : IEntityTypeConfiguration<MerchantInventoryAvailabilityObservation>
{
    public void Configure(EntityTypeBuilder<MerchantInventoryAvailabilityObservation> builder)
    {
        builder.ToTable("MerchantInventoryAvailabilityObservations", table =>
        {
            table.HasCheckConstraint("CK_MerchantInventoryAvailabilityObservations_Quantities",
                "[OnHandUnits] >= 0 AND [ReservedUnits] >= 0 AND [UnavailableUnits] >= 0 AND [SellableUnits] >= 0 AND [ReservedUnits] + [UnavailableUnits] <= [OnHandUnits] AND [SellableUnits] = [OnHandUnits] - [ReservedUnits] - [UnavailableUnits]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BusinessId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.ProductId).IsRequired();
        builder.Property(x => x.VariantId);
        builder.Property(x => x.CapturedAtUtc).IsRequired();
        builder.Property(x => x.OnHandUnits).IsRequired();
        builder.Property(x => x.ReservedUnits).IsRequired();
        builder.Property(x => x.UnavailableUnits).IsRequired();
        builder.Property(x => x.SellableUnits).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SourceRecordKey).HasMaxLength(180).IsRequired();
        builder.HasIndex(x => new { x.BusinessId, x.SourceRecordKey }).IsUnique();
        builder.HasIndex(x => new { x.BusinessId, x.BranchId, x.ProductId, x.VariantId, x.CapturedAtUtc });
    }
}

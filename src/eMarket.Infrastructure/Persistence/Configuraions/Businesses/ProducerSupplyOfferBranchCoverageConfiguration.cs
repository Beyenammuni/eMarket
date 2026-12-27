using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Businesses;

public sealed class ProducerSupplyOfferBranchCoverageConfiguration : IEntityTypeConfiguration<ProducerSupplyOfferBranchCoverage>
{
    public void Configure(EntityTypeBuilder<ProducerSupplyOfferBranchCoverage> builder)
    {
        builder.ToTable("ProducerSupplyOfferBranchCoverages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SupplyOfferId).IsRequired();
        builder.Property(x => x.BranchId)
            .HasConversion(id => id.Value, value => BranchId.Create(value)).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<ProducerSupplyOffer>().WithMany()
            .HasForeignKey(x => x.SupplyOfferId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SupplyOfferId, x.BranchId }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.IsActive });
    }
}

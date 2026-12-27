using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Procurement;

public sealed class SupplierPurchaseOrderEtaRevisionConfiguration : IEntityTypeConfiguration<SupplierPurchaseOrderEtaRevision>
{
    public void Configure(EntityTypeBuilder<SupplierPurchaseOrderEtaRevision> builder)
    {
        builder.ToTable("SupplierPurchaseOrderEtaRevisions", table =>
            table.HasCheckConstraint("CK_SupplierPurchaseOrderEtaRevisions_RevisionNumber", "[RevisionNumber] > 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SupplierPurchaseOrderId).IsRequired();
        builder.Property(x => x.RevisionNumber).IsRequired();
        builder.Property(x => x.PreviousCommittedArrivalAtUtc);
        builder.Property(x => x.CommittedArrivalAtUtc).IsRequired();
        builder.Property(x => x.ChangedByUserId)
            .HasConversion(id => id.Value, value => UserId.Create(value)).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.ChangedAtUtc).IsRequired();

        builder.HasOne<SupplierPurchaseOrder>().WithMany()
            .HasForeignKey(x => x.SupplierPurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.SupplierPurchaseOrderId, x.RevisionNumber }).IsUnique();
        builder.HasIndex(x => new { x.SupplierPurchaseOrderId, x.ChangedAtUtc });
        builder.HasIndex(x => x.ChangedByUserId);
    }
}

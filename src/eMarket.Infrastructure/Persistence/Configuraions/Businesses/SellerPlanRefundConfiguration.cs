using eMarket.Domain.Businesses.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Businesses;

public sealed class SellerPlanRefundConfiguration : IEntityTypeConfiguration<SellerPlanRefund>
{
    public void Configure(EntityTypeBuilder<SellerPlanRefund> builder)
    {
        builder.ToTable("SellerPlanRefunds", table =>
            table.HasCheckConstraint("CK_SellerPlanRefunds_Amount", "[Amount] > 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SellerPlanPaymentId).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.ProviderReference).HasMaxLength(200);
        builder.Property(x => x.ErrorCode).HasMaxLength(100);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CompletedAtUtc);

        builder.HasOne<SellerPlanPayment>()
            .WithMany()
            .HasForeignKey(x => x.SellerPlanPaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.SellerPlanPaymentId, x.Status });
    }
}

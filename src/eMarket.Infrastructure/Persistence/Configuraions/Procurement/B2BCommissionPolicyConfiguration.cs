using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using eMarket.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Procurement;

public sealed class B2BCommissionPolicyConfiguration : IEntityTypeConfiguration<B2BCommissionPolicy>
{
    public void Configure(EntityTypeBuilder<B2BCommissionPolicy> builder)
    {
        builder.ToTable("B2BCommissionPolicies", table =>
            table.HasCheckConstraint("CK_B2BCommissionPolicies_Rate", "[Rate] >= 0 AND [Rate] <= 100"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Rate).HasPrecision(5, 2).IsRequired();
        builder.Property(x => x.CreatedByUserId)
            .HasConversion(x => x.Value, value => UserId.Create(value)).IsRequired();
        builder.Property(x => x.EffectiveFromUtc).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.IsActive).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasIndex(x => x.EffectiveFromUtc);
    }
}

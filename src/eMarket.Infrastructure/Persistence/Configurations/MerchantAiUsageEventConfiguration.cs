using eMarket.Domain.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations;

public sealed class MerchantAiUsageEventConfiguration
    : IEntityTypeConfiguration<MerchantAiUsageEvent>
{
    public void Configure(EntityTypeBuilder<MerchantAiUsageEvent> builder)
    {
        builder.ToTable("MerchantAiUsageEvents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
    }
}

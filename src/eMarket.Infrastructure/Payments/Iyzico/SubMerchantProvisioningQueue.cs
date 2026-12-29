using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Payments.Iyzico;

internal sealed class ProvisioningJob
{
    public Guid BusinessId { get; init; }
    public int Attempts { get; set; }
    public bool Dispatched { get; set; }
    public string? LastFailure { get; set; }
    public DateTime? NextAttemptUtc { get; set; }
    public Guid Version { get; set; }
}

internal sealed class ProvisioningJobConfiguration : IEntityTypeConfiguration<ProvisioningJob>
{
    public void Configure(EntityTypeBuilder<ProvisioningJob> builder)
    {
        builder.ToTable("SubMerchantJobs");
        builder.HasKey(x => x.BusinessId);
        builder.Property(x => x.BusinessId).ValueGeneratedNever();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.Property(x => x.LastFailure).HasMaxLength(100);
        builder.HasIndex(x => x.NextAttemptUtc);
    }
}

internal sealed class SubMerchantProvisioningQueue(AppDbContext db) : ISubMerchantProvisioningQueue
{
    // Staged in the caller's unit of work. Approval may reawaken a completed job.
    public async ValueTask QueueAsync(Guid businessId, CancellationToken cancellationToken = default)
    {
        var jobs = db.Set<ProvisioningJob>();
        var job = await jobs.FindAsync([businessId], cancellationToken);
        if (job == null)
        {
            job = new() { BusinessId = businessId };
            jobs.Add(job);
        }
        job.Version = Guid.NewGuid();
        job.NextAttemptUtc = DateTime.UtcNow;
        job.Attempts = 0;
        job.LastFailure = null;
        // Never erase the dispatch marker when approval races provider acknowledgement.
    }
}

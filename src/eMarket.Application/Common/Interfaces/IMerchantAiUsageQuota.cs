namespace eMarket.Application.Common.Interfaces;

public interface IMerchantAiUsageQuota
{
    Task<bool> TryAcquireAsync(
        Guid userId,
        int limit,
        TimeSpan window,
        CancellationToken cancellationToken = default);
}

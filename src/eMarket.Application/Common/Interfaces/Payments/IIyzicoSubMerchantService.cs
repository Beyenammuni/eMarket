namespace eMarket.Application.Common.Interfaces.Payments;

public interface IIyzicoSubMerchantService
{
    Task<SubMerchantProvisioningResult> RetrieveAsync(Guid businessId, CancellationToken cancellationToken);
    Task<SubMerchantProvisioningResult> CreateAsync(
        Guid businessId,
        CancellationToken cancellationToken = default);
    Task<SubMerchantProvisioningResult> UpdatePersonalSubMerchantAsync(
        Guid businessId,
        CancellationToken cancellationToken = default);
}

public sealed record SubMerchantProvisioningResult(
    bool IsSuccess,
    string? SubMerchantKey,
    string? Status,
    string? Error);



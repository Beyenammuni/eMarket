using Microsoft.Extensions.Configuration;

namespace eMarket.Infrastructure.Identity;

public static class ProductionReturnUrlValidator
{
    public static void Validate(IConfiguration configuration)
    {
        var allowedHosts = configuration
            .GetSection("Payments:AllowedReturnHosts")
            .Get<string[]>() ?? [];

        ValidateUrl(configuration, "Payments:OrderReturnUrl", allowedHosts);
        ValidateUrl(configuration, "Payments:SellerPlanReturnUrl", allowedHosts);
    }

    private static void ValidateUrl(
        IConfiguration configuration,
        string key,
        IReadOnlyCollection<string> allowedHosts)
    {
        var value = configuration[key];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            uri.IsLoopback ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !allowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{key} must be an absolute HTTPS URL with a host in Payments:AllowedReturnHosts in production.");
        }
    }
}

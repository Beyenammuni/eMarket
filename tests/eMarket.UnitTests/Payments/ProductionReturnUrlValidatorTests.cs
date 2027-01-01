using eMarket.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;

namespace eMarket.UnitTests.Payments;

public sealed class ProductionReturnUrlValidatorTests
{
    [Fact]
    public void ValidHttpsUrlsOnAllowedHostsAreAccepted()
    {
        var configuration = Build(
            "https://shop.example.test/customer/payment-result",
            "https://shop.example.test/subscription/checkout",
            "shop.example.test");

        ProductionReturnUrlValidator.Validate(configuration);
    }

    [Theory]
    [InlineData(null, "https://shop.example.test/subscription/checkout")]
    [InlineData("http://shop.example.test/customer/payment-result", "https://shop.example.test/subscription/checkout")]
    [InlineData("https://localhost/customer/payment-result", "https://shop.example.test/subscription/checkout")]
    [InlineData("https://untrusted.example/customer/payment-result", "https://shop.example.test/subscription/checkout")]
    public void InvalidOrderReturnUrlIsRejected(string? orderUrl, string sellerUrl)
    {
        var configuration = Build(orderUrl, sellerUrl, "shop.example.test");

        Assert.Throws<InvalidOperationException>(
            () => ProductionReturnUrlValidator.Validate(configuration));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://shop.example.test/subscription/checkout")]
    [InlineData("https://localhost/subscription/checkout")]
    [InlineData("https://untrusted.example/subscription/checkout")]
    public void InvalidSellerPlanReturnUrlIsRejected(string? sellerUrl)
    {
        var configuration = Build(
            "https://shop.example.test/customer/payment-result",
            sellerUrl,
            "shop.example.test");

        Assert.Throws<InvalidOperationException>(
            () => ProductionReturnUrlValidator.Validate(configuration));
    }

    private static IConfiguration Build(
        string? orderUrl,
        string? sellerUrl,
        string allowedHost)
    {
        var values = new Dictionary<string, string?>
        {
            ["Payments:OrderReturnUrl"] = orderUrl,
            ["Payments:SellerPlanReturnUrl"] = sellerUrl,
            ["Payments:AllowedReturnHosts:0"] = allowedHost
        };

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }
}

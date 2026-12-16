using System.Net;
using System.Text;
using eMarket.Application.Nutrition.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace eMarket.UnitTests.Nutrition;

public sealed class OpenFoodFactsNutritionDataProviderTests
{
    [Fact]
    public async Task FindByBarcodeAsync_Should_RetryTransientServerFailure()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            calls++;
            return calls == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse("""
                  {"product":{"product_name":"Oats","nutriments":{"energy-kcal_100g":100}}}
                  """);
        });
        var provider = CreateProvider(handler);

        var result = await provider.FindByBarcodeAsync("1234567890123");

        calls.Should().Be(2);
        result.Should().NotBeNull();
        result!.ProductName.Should().Be("Oats");
    }

    [Fact]
    public async Task FindByBarcodeAsync_Should_NotRetryNotFound()
    {
        var calls = 0;
        var provider = CreateProvider(new StubHttpMessageHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        var result = await provider.FindByBarcodeAsync("1234567890123");

        calls.Should().Be(1);
        result.Should().BeNull();
    }

    private static OpenFoodFactsNutritionDataProvider CreateProvider(
        HttpMessageHandler handler)
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://example.test/")
        };

        return new OpenFoodFactsNutritionDataProvider(
            client,
            NullLogger<OpenFoodFactsNutritionDataProvider>.Instance);
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(responseFactory(request));
    }
}

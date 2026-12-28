using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using eMarket.Api.Endpoints.Orders;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eMarket.IntegrationTests;

public sealed class OrderSecurityEndpointTests
{
    [Theory]
    [InlineData("/api/orders/00000000-0000-0000-0000-000000000001/processing")]
    [InlineData("/api/orders/00000000-0000-0000-0000-000000000001/ship")]
    [InlineData("/api/orders/00000000-0000-0000-0000-000000000001/deliver")]
    public async Task Customer_cannot_call_seller_order_operations(string path)
    {
        await using var app = await CreateAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Test", "Customer");

        var response = await client.PatchAsync(path, content: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Customer_payment_endpoint_is_not_registered()
    {
        await using var app = await CreateAppAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Test", "Customer");

        var response = await client.PatchAsync(
            "/api/orders/00000000-0000-0000-0000-000000000001/pay",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<WebApplication> CreateAppAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
        builder.Services.AddAuthorization();

        // Authorization must reject these requests before any application command is dispatched.
        builder.Services.AddSingleton<ISender>(_ =>
            throw new InvalidOperationException("The sender must not be resolved for rejected requests."));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapOrderEndpoints();
        await app.StartAsync();
        return app;
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var authorization = Request.Headers.Authorization.ToString();
            if (!authorization.StartsWith("Test ", StringComparison.Ordinal))
                return Task.FromResult(AuthenticateResult.NoResult());

            var role = authorization["Test ".Length..];
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "integration-user"),
                    new Claim(ClaimTypes.Role, role)
                ],
                Scheme.Name);

            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}

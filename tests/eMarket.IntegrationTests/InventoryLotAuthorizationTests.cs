using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using eMarket.Api.Endpoints.Inventory;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eMarket.IntegrationTests;

public sealed class InventoryLotAuthorizationTests
{
    [Theory]
    [InlineData("GET", "/api/seller/inventory/write-offs?businessId=11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "/api/seller/inventory/lots/11111111-1111-1111-1111-111111111111/write-off")]
    public async Task Inventory_write_off_endpoints_reject_anonymous_requests_before_resolving_services(
        string method,
        string path)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
        builder.Services.AddAuthorization();

        builder.Services.AddScoped<ICurrentUser>(_ =>
            throw new InvalidOperationException("Current user must not be resolved for anonymous requests."));
        builder.Services.AddScoped<IBusinessAuthorization>(_ =>
            throw new InvalidOperationException("Business authorization must not be resolved for anonymous requests."));
        builder.Services.AddScoped<IBusinessDbContext>(_ =>
            throw new InvalidOperationException("Database context must not be resolved for anonymous requests."));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapInventoryLotEndpoints();

        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method == "POST")
                request.Content = new StringContent(
                    """{"businessId":"11111111-1111-1111-1111-111111111111","requestId":"22222222-2222-2222-2222-222222222222","quantity":1,"reason":1,"note":null}""",
                    System.Text.Encoding.UTF8,
                    "application/json");

            var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(AuthenticateResult.NoResult());
    }
}

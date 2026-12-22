using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using eMarket.Api.Endpoints.Inventory;
using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eMarket.IntegrationTests;

public sealed class MerchantReplenishmentAuthorizationTests
{
    [Fact]
    public async Task Replenishment_endpoint_rejects_anonymous_requests_before_resolving_planner()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
        builder.Services.AddAuthorization();

        // Minimal API validates handler parameter binding at startup. Register the
        // concrete dependencies so they are recognized as services, but fail if
        // authorization ever allows this anonymous request to reach the planner.
        builder.Services.AddSingleton<ICurrentUser, AnonymousCurrentUser>();
        builder.Services.AddScoped<MerchantReplenishmentPlanningService>(_ =>
            throw new InvalidOperationException("The planner must not be resolved for anonymous requests."));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMerchantReplenishmentEndpoints();

        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        try
        {
            var response = await client.GetAsync(
                $"/api/seller/ai/replenishment?businessId={Guid.NewGuid()}&branchId={Guid.NewGuid()}");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    private sealed class AnonymousCurrentUser : ICurrentUser
    {
        public UserId? UserId => null;
        public BusinessId? BusinessId => null;
        public string? Email => null;
        public bool IsAuthenticated => false;
        public IReadOnlyCollection<string> Roles => Array.Empty<string>();
        public BusinessRole? BusinessRole => null;
        public bool IsInRole(string role) => false;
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

            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "integration-user")],
                Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}

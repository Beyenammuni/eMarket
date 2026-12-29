using System.Net;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using System.Net.Http.Json;
using System.Text.Json;
using eMarket.Api.Common;
using eMarket.Api.Endpoints.Identity;
using eMarket.Api.Endpoints.Orders;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using eMarket.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace eMarket.IntegrationTests;

public sealed partial class BackendSqlTests
{
    [Fact]
    public async Task Http_LoginTenantBoundariesCookieLogoutAndThrottle()
    {
        await using var db = database.Open();
        var alice = Account("httpowner","+905000000108");
        var bob = Account("httpother","+905000000109");
        var a = Store(alice,"HTTP Alpha");
        var b = Store(bob,"HTTP Bravo");
        const string password = "Fixture!Pass92";
        db.AddRange(alice,bob,a,b,new UserCredential(alice.Id,new PasswordHasher().Hash(password)),
            new UserRoleAssignment(alice.Id,UserRole.Seller));
        Order SeedOrder(Business shop, User owner)
        {
            var branch = Branch.Create(shop.Id,"Main Branch","Demo Address","Batman","Merkez",
                owner.PhoneNumber.Value,null,null,true).Value!;
            var address = DeliveryAddress.Create("Demo Customer",owner.PhoneNumber.Value,"Test address","Batman",
                "Merkez","72000","Test","Test Street","1","1",null,null).Value!;
            var order = Order.Create(owner.Id,shop.Id,branch.Id,address,0m).Value!;
            db.AddRange(branch,order);
            return order;
        }
        var first = SeedOrder(a,alice);
        var second = SeedOrder(b,bob);
        await db.SaveChangesAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddConfiguration(config);
        builder.Configuration["RateLimiting:AuthPermitLimit"] = "4";
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddIdentityServices(builder.Configuration);
        builder.Services.RemoveAll<IHostedService>(); // Only HTTP and isolated SQL, no external workers.
        builder.Services.AddRequestLimits(builder.Configuration);
        await using var app = builder.Build();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapAuthEndpoints();
        app.MapOrderEndpoints();
        await app.StartAsync();

        using var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new(app.Urls.Single()) };
        var own = "/api/orders/business/"+a.Id.Value;
        var foreign = "/api/orders/business/"+b.Id.Value;
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(own)).StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login",new { email=alice.Email.Value,password });
        Assert.Equal(HttpStatusCode.OK,login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        foreach (var attribute in new[] { "httponly","secure","samesite=none","path=/api/auth" })
            Assert.Contains(attribute,cookie,StringComparison.OrdinalIgnoreCase);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.TryGetProperty("refreshToken",out _));
        client.DefaultRequestHeaders.Authorization = new("Bearer",body.GetProperty("accessToken").GetString());
        client.DefaultRequestHeaders.Add("Cookie",cookie.Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync(own)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync(own+"/"+first.Id.Value)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(own+"/"+second.Id.Value)).StatusCode);
        client.DefaultRequestHeaders.Add("X-Business-Id",a.Id.Value.ToString());
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(foreign)).StatusCode);
        client.DefaultRequestHeaders.Add("Origin","https://other.test");
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsync("/api/auth/refresh",null)).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin","https://shop.test");
        Assert.Equal(HttpStatusCode.OK,(await client.PostAsync("/api/auth/refresh",null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsync("/api/auth/logout",null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(own)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests,(await client.PostAsync("/api/auth/refresh",null)).StatusCode);
    }
}

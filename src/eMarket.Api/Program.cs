using Amazon.S3;
using Amazon.S3.Model;
using eMarket.Api.Common;
using eMarket.Api.Common.Business;
using eMarket.Api.Endpoints.Admin;
using eMarket.Api.Endpoints.Businesses.Queries;
using eMarket.Api.Endpoints.Auth;
using eMarket.Api.Endpoints.Catalog.Categories;
using eMarket.Api.Endpoints.Catalog.Products;
using eMarket.Api.Endpoints.Identity;
using eMarket.Api.Endpoints.Inventory;
using eMarket.Api.Endpoints.Procurement;
using eMarket.Api.Endpoints.Notifications;
using eMarket.Api.Endpoints.Nutrition;
using eMarket.Api.Endpoints.Orders;
using eMarket.Api.Endpoints.Payments;
using eMarket.Api.Endpoints.Promotions;
using eMarket.Api.Endpoints.Reports;
using eMarket.Api.Endpoints.Sales.Carts;
using eMarket.Api.Endpoints.Seller;
using eMarket.Api.Endpoints.Subscriptions;
using eMarket.Api.Hubs;
using eMarket.Api.Services;
using eMarket.Application.AI.Abstractions;
using eMarket.Application.Catalog.Categories.Commands.UpdateCategory;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.AI.Shopping.Services;
using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.AI.Retail;
using eMarket.Application.Shopping.AdaptiveBasket;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Infrastructure.AI;
using eMarket.Infrastructure.Health;
using eMarket.Infrastructure.Identity;
using eMarket.Infrastructure.Persistence.Seeders;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] =
            context.HttpContext.TraceIdentifier;
    };
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSignalR();
builder.Services.AddScoped<
    INotificationRealtimeSender,
    SignalRNotificationRealtimeSender>();
builder.Services.AddResponseCompression();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0)
            return;

        policy.WithOrigins(origins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddRequestLimits(builder.Configuration);

builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition(
        "Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Enter: Bearer {your JWT token}"
        });

    options.AddSecurityRequirement(document =>
    {
        var schemeReference = new OpenApiSecuritySchemeReference("Bearer", document);
        return new OpenApiSecurityRequirement { [schemeReference] = [] };
    });
});


builder.Services.AddScoped<IBusinessContext, BusinessContext>();
builder.Services.AddScoped<ShoppingProductSearchService>();
builder.Services.AddSingleton<AdaptiveBasketOptimizer>();
builder.Services.AddSingleton<PazoraUnifiedDecisionEngine>();
builder.Services.AddScoped<PazoraUnifiedDecisionService>();
builder.Services.AddScoped<MerchantReplenishmentPlanningService>();
builder.Services.AddScoped<MerchantVariantDemandForecastService>();
builder.Services.AddScoped<MerchantRetailEvidenceService>();
builder.Services.AddHealthChecks()

    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Services.AddIdentityServices(builder.Configuration);
builder.Services.AddScoped<AdminSeeder>();
builder.Services.AddScoped<SellerPlanSeeder>();
var app = builder.Build();


app.UseExceptionHandler();

var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};

foreach (var proxy in app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
{
    if (!IPAddress.TryParse(proxy, out var address))
        throw new InvalidOperationException($"ForwardedHeaders:KnownProxies contains an invalid IP address: {proxy}");
    forwardedHeaders.KnownProxies.Add(address);
}

if (app.Configuration.GetValue("ForwardedHeaders:TrustAllProxies", false))
{
    forwardedHeaders.KnownIPNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
}

app.UseForwardedHeaders(forwardedHeaders);

// Swagger remains available by default in Development. On hosted environments,
// it must be explicitly enabled and protected with HTTP Basic credentials.
var swaggerEnabled = app.Environment.IsDevelopment()
    || app.Configuration.GetValue<bool>("Swagger:Enabled");
var swaggerUsername = app.Configuration["Swagger:Username"];
var swaggerPassword = app.Configuration["Swagger:Password"];

if (swaggerEnabled && !app.Environment.IsDevelopment())
{
    if (string.IsNullOrWhiteSpace(swaggerUsername)
        || string.IsNullOrWhiteSpace(swaggerPassword))
    {
        throw new InvalidOperationException(
            "Swagger is enabled outside Development, but Swagger:Username or Swagger:Password is missing.");
    }

    app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/swagger"))
        {
            await next();
            return;
        }

        var authorized = false;
        var authorization = context.Request.Headers.Authorization.ToString();

        if (context.Request.IsHttps
            && authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var encodedCredentials = authorization["Basic ".Length..].Trim();
                var decodedCredentials = System.Text.Encoding.UTF8.GetString(
                    Convert.FromBase64String(encodedCredentials));
                var separatorIndex = decodedCredentials.IndexOf(':');

                if (separatorIndex > 0)
                {
                    var suppliedUsername = decodedCredentials[..separatorIndex];
                    var suppliedPassword = decodedCredentials[(separatorIndex + 1)..];
                    var usernameMatches = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(suppliedUsername),
                        System.Text.Encoding.UTF8.GetBytes(swaggerUsername));
                    var passwordMatches = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(suppliedPassword),
                        System.Text.Encoding.UTF8.GetBytes(swaggerPassword));

                    authorized = usernameMatches && passwordMatches;
                }
            }
            catch (FormatException)
            {
                authorized = false;
            }
        }

        if (!authorized)
        {
            context.Response.Headers.WWWAuthenticate =
                "Basic realm=\\"Pazora Staging Swagger\\", charset=\\"UTF-8\\"";
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await next();
    });
}

app.UseResponseCompression();
if (app.Configuration.GetValue("Security:UseHttpsRedirection", app.Environment.IsDevelopment()))
    app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers.XXSSProtection = "0";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";

    if (!context.Request.Path.StartsWithSegments("/swagger"))
    {
        context.Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; frame-ancestors 'none'";
    }

    await next();
});


if (swaggerEnabled)
{
    app.MapSwagger();
    app.MapSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
}).AllowAnonymous();
app.MapAssignSellerRoleEndpoint();
app.MapCartEndpoints();
app.MapAdaptiveBasketEndpoints();
app.MapRecipeEndpoints();
app.MapCategoryEndpoints();
app.MapProductEndpoints();
app.MapBusinessEndpoints();
app.MapOrderEndpoints();
app.MapPaymentEndpoints();
app.MapPlatformRevenueEndpoints();
app.MapIyzicoSettlementReconciliationEndpoints();
app.MapMarketplaceApprovalReconciliationEndpoints();
app.MapGetSellerDashboardEndpoint();
app.MapGetAdvancedSalesReportEndpoint();
app.MapGetMerchantAiInsightsEndpoint();
app.MapGetMerchantDemandBacktestEndpoint();
app.MapAskMerchantAiQuestionEndpoint();
app.MapGetMerchantSurplusOpportunitiesEndpoint();
app.MapGetAdvancedInventoryEndpoint();
app.MapInventoryLotEndpoints();
app.MapMerchantReplenishmentEndpoints();
app.MapMerchantVariantDemandForecastEndpoints();
app.MapMerchantRetailEvidenceEndpoints();
app.MapMerchantRetailEvidenceImportEndpoints();
app.MapProducerSupplyOfferEndpoints();
app.MapSupplierPurchaseOrderEndpoints();
app.MapB2BPurchaseOrderPaymentEndpoints();
app.MapB2BPurchaseOrderRefundEndpoints();
app.MapB2CPaymentRefundEndpoints();
app.MapGetAdvancedOrderAnalyticsEndpoint();
app.MapGetStorePerformanceReportEndpoint();
app.MapAuthEndpoints();
app.MapSubscriptionEndpoints();
app.MapAdminEndpoints();
app.MapSellerPlanEndpoints();
app.MapGetSellerPlanPaymentsEndpoint();
app.MapSellerPlanManagementEndpoints();
app.MapSellerPlanRefundEndpoints();
app.MapApproveBusinessEndpoint();
app.MapCloseBusinessEndpoint();
app.MapUserEndpoints();
app.MapUserAddressesEndpoints();
app.MapCreatePromotionEndpoint();
app.MapGetPromotionsEndpoint();
app.MapGetActivePromotionsEndpoint();
app.MapPausePromotionEndpoint();
app.MapCancelPromotionEndpoint();
app.MapUpdatePromotionEndpoint();
app.MapActivatePromotionEndpoint();
app.MapCustomerShoppingAiEndpoints();
app.MapGetPromotionByIdEndpoint();
app.MapCustomerHealthProfileEndpoints();
app.MapCustomerWishlistEndpoints();
app.MapCustomerUnifiedDecisionEndpoints();
app.MapCustomerSmartBasketEndpoints();
app.MapNotificationsEndpoints();
app.MapHub<NotificationsHub>("/hubs/notifications")
   .RequireAuthorization();
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider
        .GetRequiredService<AdminSeeder>();

    await seeder.SeedAsync();

    var sellerPlanSeeder = scope.ServiceProvider
    .GetRequiredService<SellerPlanSeeder>();

    await sellerPlanSeeder.SeedAsync();

    if (app.Environment.IsDevelopment())
    {
        var nutritionSeeder = scope.ServiceProvider
            .GetRequiredService<NutritionTestSeeder>();

        await nutritionSeeder.SeedAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/storage-test", async (
        IAmazonS3 s3Client,
        IConfiguration configuration) =>
    {
        var bucketName = configuration["BackblazeB2:BucketName"];

        try
        {
            var response = await s3Client.ListObjectsV2Async(
                new ListObjectsV2Request
                {
                    BucketName = bucketName,
                    MaxKeys = 1
                });

            return Results.Ok(new
            {
                Success = true,
                Message = "Backblaze B2 connection successful."
            });
        }
        catch (AmazonS3Exception ex)
        {
            return Results.Problem(
                title: "Backblaze B2 connection failed",
                detail: $"S3 Error: {ex.ErrorCode} - {ex.Message}",
                statusCode: 502);
        }
    });
}

app.Run();

public partial class Program;

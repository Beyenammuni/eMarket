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
using eMarket.Application.Shopping.AdaptiveBasket;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Infrastructure.AI;
using eMarket.Infrastructure.Health;
using eMarket.Infrastructure.Identity;
using eMarket.Infrastructure.Persistence.Seeders;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using System.Threading.RateLimiting;
using System.Security.Claims;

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

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:PermitLimit", 120),
                Window = TimeSpan.FromSeconds(builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60)),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:AuthPermitLimit", 10),
                Window = TimeSpan.FromSeconds(builder.Configuration.GetValue("RateLimiting:AuthWindowSeconds", 60)),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("merchant-ai", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.User.FindFirst("sub")?.Value
                ?? GetClientKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:MerchantAiPermitLimit", 30),
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        await ApiResults.WriteProblemAsync(
            context.HttpContext.Response,
            StatusCodes.Status429TooManyRequests,
            "Too Many Requests",
            "Please retry later.",
            "RateLimit.Exceeded",
            cancellationToken);
    };
});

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

if (app.Configuration.GetValue("ForwardedHeaders:TrustAllProxies", true))
{
    forwardedHeaders.KnownNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
}

app.UseForwardedHeaders(forwardedHeaders);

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


if (app.Environment.IsDevelopment())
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
app.MapGetSellerDashboardEndpoint();
app.MapGetAdvancedSalesReportEndpoint();
app.MapGetMerchantAiInsightsEndpoint();
app.MapAskMerchantAiQuestionEndpoint();
app.MapGetMerchantSurplusOpportunitiesEndpoint();
app.MapGetAdvancedInventoryEndpoint();
app.MapInventoryLotEndpoints();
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

static string GetClientKey(HttpContext context)
    => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

public partial class Program;

using Amazon.Runtime;
using Amazon.S3;
using eMarket.Api.Common.Authentication;
using eMarket.Application.AI.Abstractions;
using eMarket.Application.AI.Merchant;
using eMarket.Application.AI.Nutrition.Abstractions;
using eMarket.Application.AI.Nutrition.Services;
using eMarket.Application.AI.Shopping.Abstractions;
using eMarket.Application.AI.Shopping.Services;
using eMarket.Application.Behaviors;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Nutrition;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Scoring;
using eMarket.Application.Nutrition.Services;
using eMarket.Application.Nutrition.Recommendations;
using eMarket.Application.Nutrition.Suitability;
using eMarket.Application.Nutrition.Recipes;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Application.Services;
using eMarket.Infrastructure.Admin;
using eMarket.Infrastructure.AI;
using eMarket.Infrastructure.BackgroundJobs;
using eMarket.Infrastructure.Identity.Jwt;
using eMarket.Infrastructure.Messaging;
using eMarket.Infrastructure.Payments.Iyzico;
using eMarket.Infrastructure.Persistence;
using eMarket.Infrastructure.Persistence.Interceptors;
using eMarket.Infrastructure.Persistence.Repositories;
using eMarket.Infrastructure.Persistence.Seeders;
using eMarket.Infrastructure.Security;
using eMarket.Infrastructure.Services;
using eMarket.Infrastructure.Storage.CloudflareR2;
using eMarket.Infrastructure.Subscriptions;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Resend;
using System.Text;

namespace eMarket.Infrastructure.Identity;

public static class DependencyInjection
{
    public static void AddIdentityServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(
                typeof(IAssemplyMarker).Assembly);
        });

        services.AddValidatorsFromAssembly(
            typeof(IAssemplyMarker).Assembly);

        services.AddTransient(
            typeof(IPipelineBehavior<,>),
            typeof(ValidationBehavior<,>));

        services.AddScoped<PublishDomainEventsInterceptor>();
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection"));

            options.AddInterceptors(
                serviceProvider.GetRequiredService<PublishDomainEventsInterceptor>());
        });
        services.AddScoped<OrderPaymentConfirmationService>();
        services.AddScoped<OrderStockReleaseService>();
        services.AddHostedService<ExpiredOrderPaymentWorker>();
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IUserRepository,UserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IBusinessRepository, BusinessRepository>();
        services.AddScoped<ISellerDashboardRepository, SellerDashboardRepository>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<ISubMerchantProvisioningQueue,
    SubMerchantProvisioningQueue>();

        services.AddScoped<IIyzicoSubMerchantService,
            IyzicoSubMerchantService>();

        services.AddScoped<IIyzicoMarketplaceApprovalGateway,
            IyzicoMarketplaceApprovalGateway>();

        services.AddHostedService<SubMerchantProvisioningWorker>();
        services.AddHostedService<IyzicoMarketplaceApprovalWorker>();

        services.AddScoped<IBusinessAuthorization,
            BusinessAuthorization>();

        services.AddHttpContextAccessor();

        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<NutritionScoreCalculator>();
        services.AddScoped<RecipeNutritionService>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<eMarket.Application.Nutrition.Basket.NutritionBasketCalculator>();
        services.AddScoped<NutritionAiIntentParser>();
        services.AddScoped<INutritionAiAssistant, NutritionAiAssistant>();
        // Nutrition Analysis
        services.AddScoped<AllergenSafetyEvaluator>();
        services.AddScoped<NutritionSuitabilityEvaluator>();
        services.AddScoped<DietaryCompatibilityEvaluator>();
        services.AddScoped<NutritionRecommendationEngine>();
        services.AddScoped<NutritionRecommendationService>();
        services.AddScoped<ProductNutritionAnalysisService>();
        services.AddScoped<NutritionTestSeeder>();
        services.AddScoped<IBusinessDbContext>(sp =>
            sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ISellerPlanFeatureService, SellerPlanFeatureService>();
        services.AddScoped<ISellerPlanUsageLimitService, SellerPlanUsageLimitService>();
        services.AddScoped<ShoppingProductSearchService>();
        services.AddScoped<ICatalogDbContext>(sp =>
            sp.GetRequiredService<AppDbContext>());
        services.AddScoped<INotificationDbContext>(
    provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductReviewRepository, ProductReviewRepository>();
        services.AddScoped<IMerchantAnalyticsRepository, MerchantAnalyticsRepository>();
        services.AddScoped<MerchantAiAssistant>();
        services.AddScoped<IMerchantAiUsageQuota, SqlMerchantAiUsageQuota>();
        services.AddScoped<IPromotionPricingService, PromotionPricingService>();
        services.AddScoped<
    ISellerPlanPaymentGateway,
    IyzicoSellerPlanPaymentGateway>();
        services.AddScoped<ShoppingAiIntentParser>();
        services.AddScoped<IShoppingAiAssistant, ShoppingAiAssistant>();

        services.AddScoped<IIdentityDbContext>(sp =>
            sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IEmailService, ResendEmailService>();
        services.AddScoped<IReportsDbContext>(sp =>
    sp.GetRequiredService<AppDbContext>());
        services.AddOptions();
        services.AddHttpClient();

        services.Configure<ResendClientOptions>(options =>
        {
            options.ApiToken = configuration["Resend:ApiKey"]
                ?? throw new InvalidOperationException(
                    "Resend API key is not configured.");
        });

        services.Configure<OpenAiOptions>(
    configuration.GetSection(OpenAiOptions.SectionName));

        services.AddHttpClient<OpenAiProvider>((serviceProvider, client) =>
        {
            var options = serviceProvider
                .GetRequiredService<IOptions<OpenAiOptions>>()
                .Value;

            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });
        services.Configure<GeminiOptions>(
    configuration.GetSection(GeminiOptions.SectionName));
        services.Configure<AiProviderOptions>(
    configuration.GetSection(AiProviderOptions.SectionName));

        services.AddScoped<AiProviderFactory>();

        services.AddScoped<IAiProvider>(serviceProvider =>
            serviceProvider
                .GetRequiredService<AiProviderFactory>()
                .Create());

        services.AddHttpClient<GeminiProvider>((serviceProvider, client) =>
        {
            client.BaseAddress = new Uri(
                "https://generativelanguage.googleapis.com/v1beta/");

            var options = serviceProvider
                .GetRequiredService<IOptions<GeminiOptions>>()
                .Value;

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });
        services.AddHttpClient<IResend, ResendClient>();
        services.AddScoped<NutritionProductSearchService>();
        services.AddScoped<IAdminDashboardRepository,
            AdminDashboardRepository>();
        services.AddScoped<IUserAddressRepository, UserAddressRepository>();
        services.AddHttpClient<INutritionDataProvider, OpenFoodFactsNutritionDataProvider>(
    client =>
    {
        client.BaseAddress = new Uri("https://world.openfoodfacts.org/");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PazoraAI/1.0");
        client.Timeout = TimeSpan.FromSeconds(15);
    });
        services.AddScoped<NutritionDataImportService>();
        // Payment provider
        var paymentProvider =
            configuration["Payments:Provider"]?.Trim();

        if (!string.Equals(
                paymentProvider,
                "Iyzico",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Payments:Provider must be configured as Iyzico.");
        }

        services.Configure<IyzicoOptions>(
            configuration.GetSection(
                IyzicoOptions.SectionName));

        var iyzicoApiKey =
            configuration["Payments:Iyzico:ApiKey"];

        var iyzicoSecretKey =
            configuration["Payments:Iyzico:SecretKey"];

        var iyzicoBaseUrl =
            configuration["Payments:Iyzico:BaseUrl"];

        if (string.IsNullOrWhiteSpace(iyzicoApiKey))
        {
            throw new InvalidOperationException(
                "Payments:Iyzico:ApiKey is not configured.");
        }

        if (string.IsNullOrWhiteSpace(iyzicoSecretKey))
        {
            throw new InvalidOperationException(
                "Payments:Iyzico:SecretKey is not configured.");
        }

        if (string.IsNullOrWhiteSpace(iyzicoBaseUrl))
        {
            throw new InvalidOperationException(
                "Payments:Iyzico:BaseUrl is not configured.");
        }

        services.AddScoped<IPaymentGateway,
            IyzicoPaymentGateway>();

        services.AddScoped<ISubscriptionPaymentGateway,
            IyzicoSubscriptionGateway>();

        if (string.Equals(
                Environment.GetEnvironmentVariable(
                    "ASPNETCORE_ENVIRONMENT"),
                Environments.Production,
                StringComparison.OrdinalIgnoreCase))
        {
            var frontendUrl = configuration["App:FrontendUrl"];
            if (!Uri.TryCreate(frontendUrl, UriKind.Absolute, out var frontendUri) ||
                !string.Equals(frontendUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "App:FrontendUrl must be configured as an absolute HTTPS URL in production.");
            }

            var allowedReturnHosts =
                configuration
                    .GetSection("Payments:AllowedReturnHosts")
                    .Get<string[]>() ??
                [];

            if (allowedReturnHosts.Length == 0)
            {
                throw new InvalidOperationException(
                    "Payments:AllowedReturnHosts must be configured in production.");
            }

            ProductionReturnUrlValidator.Validate(configuration);

            if (string.IsNullOrWhiteSpace(
                    configuration["Payments:WebhookSecret"]))
            {
                throw new InvalidOperationException(
                    "Payments:WebhookSecret must be configured in production.");
            }
        }
        var dataProtectionPath =
    configuration["DataProtection:KeysPath"]
    ?? Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "Pazora",
        "DataProtection-Keys");

        services.AddDataProtection()
            .SetApplicationName("Pazora")
            .PersistKeysToFileSystem(
                new DirectoryInfo(dataProtectionPath));
        services.AddScoped<ISubscriptionDbContext>(sp =>
            sp.GetRequiredService<AppDbContext>());

        services.AddHostedService<
            SubscriptionOrderBackgroundService>();

        services.Configure<JwtOptions>(
            configuration.GetSection(
                JwtOptions.SectionName));

        services.AddScoped<IJwtService, JwtService>();
        services.AddScoped<
    ICustomerIdentityProtector,
    DataProtectionCustomerIdentityProtector>();
        var jwtSection =
            configuration.GetSection(
                JwtOptions.SectionName);
        services.AddScoped<
    ISensitiveDataProtector,
    DataProtectionSensitiveDataProtector>();
        var jwtOptions =
            jwtSection.Get<JwtOptions>()
            ?? throw new InvalidOperationException(
                "JWT configuration is missing.");

        if (string.IsNullOrWhiteSpace(
                configuration["Jwt:Key"]) ||
            Encoding.UTF8.GetByteCount(
                configuration["Jwt:Key"]!) < 32)
        {
            throw new InvalidOperationException(
                "JWT key must be configured and contain at least 32 bytes.");
        }

        if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
            string.IsNullOrWhiteSpace(jwtOptions.Audience))
        {
            throw new InvalidOperationException(
                "JWT issuer and audience are required.");
        }

        if (string.IsNullOrWhiteSpace(
                configuration.GetConnectionString(
                    "DefaultConnection")))
        {
            throw new InvalidOperationException(
                "DefaultConnection is not configured.");
        }

        // Backblaze B2 Storage
        services.Configure<CloudflareR2Options>(
            configuration.GetSection(
                CloudflareR2Options.SectionName));

        services.AddSingleton<IAmazonS3>(serviceProvider =>
        {
            var options = serviceProvider
                .GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<CloudflareR2Options>>()
                .Value;

            if (string.IsNullOrWhiteSpace(options.ServiceUrl) ||
                string.IsNullOrWhiteSpace(options.AccessKeyId) ||
                string.IsNullOrWhiteSpace(options.SecretAccessKey) ||
                string.IsNullOrWhiteSpace(options.BucketName))
            {
                throw new InvalidOperationException(
                    "Backblaze B2 configuration is incomplete.");
            }

            var credentials = new BasicAWSCredentials(
                options.AccessKeyId,
                options.SecretAccessKey);

            var config = new AmazonS3Config
            {
                ServiceURL = options.ServiceUrl,
                ForcePathStyle = true,
                AuthenticationRegion = "eu-central-003"
            };

            return new AmazonS3Client(credentials, config);
        });

        services.AddScoped<
            IFileStorageService,
            CloudflareR2FileStorageService>();


        services
            .AddAuthentication(
                JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];

                        var requestPath = context.HttpContext.Request.Path;

                        if (!string.IsNullOrEmpty(accessToken) &&
                            requestPath.StartsWithSegments("/hubs/notifications"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal!;
                        if (!Guid.TryParse(principal.FindFirst("pazora_session")?.Value, out var session) ||
                            !Guid.TryParse(principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id))
                        {
                            context.Fail("Invalid session");
                            return;
                        }
                        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        var userId = eMarket.Domain.Identity.UserId.Create(id);
                        // Reject a previously issued token immediately after a global role is withdrawn.
                        var claimed = principal.FindAll(System.Security.Claims.ClaimTypes.Role)
                            .Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
                        var roleIds = eMarket.SharedKernel.Common.Enumeration.GetAll<eMarket.Domain.Identity.UserRole>()
                            .Where(role => claimed.Contains(role.Name)).Select(role => role.Id).ToArray();
                        if (claimed.Length != roleIds.Length || !await db.RefreshTokens.AsNoTracking().AnyAsync(x =>
                            x.Id == session && x.SessionId == session && x.UserId == userId &&
                            x.SessionRevokedAt == null &&
                            db.UserRoleAssignments.Count(r => r.UserId == userId && roleIds.Contains(r.RoleId)) == roleIds.Length &&
                            db.Users.Any(u => u.Id == userId &&
                                u.Status == eMarket.Domain.Identity.UserStatus.Active), context.HttpContext.RequestAborted))
                            context.Fail("Inactive session");
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();

                        context.Response.StatusCode =
                            StatusCodes.Status401Unauthorized;

                        context.Response.ContentType =
                            "application/problem+json";

                        var problem = new ProblemDetails
                        {
                            Status =
                                StatusCodes.Status401Unauthorized,

                            Title = "Unauthorized",

                            Detail =
                                "Authentication is required or the access token is invalid."
                        };

                        problem.Extensions["errorCode"] =
                            "Auth.Unauthorized";

                        problem.Extensions["traceId"] =
                            context.HttpContext.TraceIdentifier;

                        await context.HttpContext.Response
                            .WriteAsJsonAsync(
                                problem,
                                context.HttpContext.RequestAborted);
                    },

                    OnForbidden = async context =>
                    {
                        context.Response.StatusCode =
                            StatusCodes.Status403Forbidden;

                        context.Response.ContentType =
                            "application/problem+json";

                        var problem = new ProblemDetails
                        {
                            Status =
                                StatusCodes.Status403Forbidden,

                            Title = "Forbidden",

                            Detail =
                                "You do not have permission to perform this operation."
                        };

                        problem.Extensions["errorCode"] =
                            "Auth.Forbidden";

                        problem.Extensions["traceId"] =
                            context.HttpContext.TraceIdentifier;

                        await context.HttpContext.Response
                            .WriteAsJsonAsync(
                                problem,
                                context.HttpContext.RequestAborted);
                    }
                };

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                        ValidateIssuer = true,
                        ValidIssuer = jwtOptions.Issuer,

                        ValidateAudience = true,
                        ValidAudience = jwtOptions.Audience,

                        ValidateIssuerSigningKey = true,

                        IssuerSigningKey =
                            new SymmetricSecurityKey(
                                Encoding.UTF8.GetBytes(
                                    configuration["Jwt:Key"]!)),

                        ValidateLifetime = true,

                        ClockSkew = TimeSpan.Zero
                    };
            });

        services.AddAuthorization();
    }
}

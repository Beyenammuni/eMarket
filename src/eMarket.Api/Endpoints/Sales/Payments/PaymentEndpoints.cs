using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Businesses.Commands.CompleteSellerPlanCheckout;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Sales.Payments.Commands.CompleteOrderCheckout;
using eMarket.Application.Sales.Payments.Commands.CreatePayment;
using eMarket.Application.Sales.Payments.Queries.GetOrderPaymentStatus;
using eMarket.Application.Sales.Payments.Queries.GetSubscriptionPayment;
using eMarket.Application.Subscriptions.Commands.CompleteSubscriptionCheckout;
using eMarket.Application.Subscriptions.Commands.CreateSubscriptionPayment;
using eMarket.Domain.Payments;
using eMarket.SharedKernel.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace eMarket.Api.Endpoints.Payments;

public static class PaymentEndpoints
{

    // Commands
    public static IEndpointRouteBuilder MapPaymentEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/payments")
            .WithTags("Payments");

        // Order payment
        group.MapPost(
            "/orders/{orderId:guid}",
            CreatePayment)
            .RequireRoles(Roles.Customer);


        // Subscription monthly payment
        group.MapPost(
            "/subscriptions/{subscriptionId:guid}",
            CreateSubscriptionPayment)
            .RequireRoles(Roles.Customer);

        group.MapGet(
    "/subscriptions/{subscriptionId:guid}",
    GetSubscriptionPayment)
    .RequireRoles(Roles.Customer);

        group.MapGet(
    "/subscriptions/checkout-result",
    GetSubscriptionCheckoutResult)
    .RequireRoles(Roles.Customer);
        group.MapPost(
    "/subscriptions/checkout-callback",
    SubscriptionCheckoutCallback);

        group.MapPost(
    "/orders/checkout-callback",
    OrderCheckoutCallback);
        group.MapPost(
    "/seller-plans/checkout-callback",
    SellerPlanCheckoutCallback);
        group.MapPost(
    "/subscriptions/complete",
    CompleteSubscriptionCheckout)
    .RequireRoles(Roles.Customer);

        group.MapGet(
    "/orders/{orderId:guid}",
    GetOrderPaymentStatus)
    .RequireRoles(Roles.Customer);

        return app;
    }

    private static async Task<IResult> CreatePayment(
        Guid orderId,
        [FromBody] CreatePaymentRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreatePaymentCommand(
                orderId,
                request.ReturnUrl),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> GetSubscriptionCheckoutResult(
    [FromQuery] string token,
    [FromServices] ISubscriptionPaymentGateway gateway,
    CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.BadRequest(new
            {
                error = "Subscription checkout token is required."
            });
        }

        var result = await gateway.GetCheckoutResultAsync(
            token,
            cancellationToken);

        if (!result.IsSuccess)
        {
            return Results.BadRequest(new
            {
                error = result.Error
            });
        }

        return Results.Ok(result);
    }

    private static async Task<IResult> SubscriptionCheckoutCallback(
     HttpRequest request,
     [FromServices] ISender sender,
     CancellationToken cancellationToken)
    {
        var token =
            request.Form["token"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.BadRequest(
                "Subscription checkout token is required.");
        }

        var paymentIdValue =
            request.Query["paymentId"].FirstOrDefault();

        if (!Guid.TryParse(
                paymentIdValue,
                out var paymentId))
        {
            return Results.BadRequest(
                "Payment ID is required.");
        }

        var result = await sender.Send(
            new CompleteSubscriptionCheckoutCommand(
                paymentId,
                token),
            cancellationToken);

        if (result.IsFailure)
        {
            return Results.BadRequest(
                result.Error);
        }

        return Results.Redirect(
            $"http://localhost:5173/subscription/checkout?token={Uri.EscapeDataString(token)}");
    }
    private static async Task<IResult> CreateSubscriptionPayment(
        Guid subscriptionId,
        [FromBody] CreateSubscriptionPaymentRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateSubscriptionPaymentCommand(
                subscriptionId,
                request.ReturnUrl),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> CompleteSubscriptionCheckout(
    [FromBody] CompleteSubscriptionCheckoutRequest request,
    [FromServices] ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CompleteSubscriptionCheckoutCommand(
                request.PaymentId,
                request.Token),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.Ok();
    }

    private static async Task<IResult> GetSubscriptionPayment(
    Guid subscriptionId,
    [FromServices] ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetSubscriptionPaymentQuery(subscriptionId),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> OrderCheckoutCallback(
    HttpRequest request,
    [FromServices] ISender sender,
     [FromServices] IConfiguration configuration,
     [FromServices] IPaymentRepository paymentRepository,
     [FromServices] IWebHostEnvironment environment,
    CancellationToken cancellationToken)
    {
        var token =
            request.Form["token"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.BadRequest(
                "Order checkout token is required.");
        }

        var paymentIdValue =
            request.Query["paymentId"].FirstOrDefault();

        if (!Guid.TryParse(
                paymentIdValue,
                out var paymentId))
        {
            return Results.BadRequest(
                "Payment ID is required.");
        }

        var result = await sender.Send(
            new CompleteOrderCheckoutCommand(
                paymentId,
                token),
            cancellationToken);

        if (result.IsFailure)
        {
            return Results.BadRequest(
                result.Error);
        }

        var returnUrl = configuration["Payments:OrderReturnUrl"];
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "Payments:OrderReturnUrl is not configured in production.");
            }

            returnUrl = "http://localhost:5173/customer/payment-result";
        }

        var separator = returnUrl.Contains('?') ? "&" : "?";

        var payment = await paymentRepository.GetByIdAsync(
    PaymentId.Create(paymentId),
    cancellationToken);

        if (payment?.OrderId is null)
            return Results.BadRequest("Order not found.");

        return Results.Redirect(
            $"{returnUrl}{separator}orderId={payment.OrderId}&paymentId={paymentId}");


    }
    private static async Task<IResult> SellerPlanCheckoutCallback(
     HttpRequest request,
     [FromServices] ISender sender,
     [FromServices] IConfiguration configuration,
     [FromServices] ILoggerFactory loggerFactory,
     [FromServices] IBusinessDbContext businessDb,
     [FromServices] IWebHostEnvironment environment,
     CancellationToken cancellationToken)
    {
        if (!HttpMethods.IsPost(request.Method) ||
            !request.HasFormContentType)
        {
            return Results.BadRequest("Invalid callback request.");
        }

        var token = request.Form["token"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.BadRequest(
                "Seller plan checkout token is required.");
        }

        var paymentIdValue = request.Query["paymentId"].FirstOrDefault();

        if (!Guid.TryParse(paymentIdValue, out var paymentId))
        {
            return Results.BadRequest("Payment ID is required.");
        }

        var result = await sender.Send(
            new CompleteSellerPlanCheckoutCommand(paymentId, token),
            cancellationToken);

        var logger = loggerFactory.CreateLogger("SellerPlanPayment");
        var configuredReturnUrl = configuration["Payments:SellerPlanReturnUrl"];
        if (!Uri.TryCreate(configuredReturnUrl, UriKind.Absolute, out var returnUri) ||
            !string.IsNullOrEmpty(returnUri.UserInfo) ||
            (environment.IsProduction() &&
             (returnUri.Scheme != Uri.UriSchemeHttps || returnUri.IsLoopback)) ||
            (!environment.IsProduction() &&
             returnUri.Scheme != Uri.UriSchemeHttps &&
             returnUri.Scheme != Uri.UriSchemeHttp))
        {
            logger.LogError("Seller plan return URL is missing or invalid.");
            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Seller plan return URL is not configured correctly.");
        }

        var returnUrl = returnUri.AbsoluteUri.TrimEnd('/');
        var separator = returnUrl.Contains('?') ? "&" : "?";
        var businessId = await businessDb.SellerPlanPayments
            .AsNoTracking()
            .Where(payment => payment.Id == paymentId)
            .Select(payment => payment.BusinessId.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var businessQuery = businessId == Guid.Empty
            ? string.Empty
            : $"&businessId={Uri.EscapeDataString(businessId.ToString())}";
        if (result.IsFailure)
        {
            logger.LogError(
                "Seller plan payment failed. PaymentId: {PaymentId}, Error: {@Error}",
                paymentId,
                result.Error);

            return Results.Redirect(
                $"{returnUrl}{separator}status=failed&paymentId={paymentId}{businessQuery}");
        }

        logger.LogInformation(
            "Seller plan payment completed successfully. PaymentId: {PaymentId}",
            paymentId);

        return Results.Redirect(
            $"{returnUrl}{separator}status=success&paymentId={paymentId}{businessQuery}");
    }
    private static async Task<IResult> GetOrderPaymentStatus(
    Guid orderId,
    [FromServices] ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetOrderPaymentStatusQuery(orderId),
            cancellationToken);

        if (result.IsFailure)
            return Results.NotFound(result.Error);

        return Results.Ok(result.Value);
    }
}


public sealed record CreatePaymentRequest(
    string ReturnUrl);

public sealed record CreateSubscriptionPaymentRequest(
    string ReturnUrl);


public sealed record CompleteSubscriptionCheckoutRequest(
    Guid PaymentId,
    string Token);

using System.Globalization;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Procurement;

public static class B2BPurchaseOrderPaymentEndpoints
{
    public static IEndpointRouteBuilder MapB2BPurchaseOrderPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/b2b/purchase-orders/{purchaseOrderId:guid}/checkout", async (
            Guid purchaseOrderId,
            ICurrentUser currentUser,
            IBusinessAuthorization authorization,
            IBusinessDbContext db,
            IUserRepository users,
            ICustomerIdentityProtector identityProtector,
            IPaymentGateway gateway,
            IConfiguration configuration,
            IHostEnvironment environment,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (purchaseOrderId == Guid.Empty)
                return Results.BadRequest(new { Error = "A valid purchase order is required." });

            var order = await db.SupplierPurchaseOrders
                .FirstOrDefaultAsync(x => x.Id == purchaseOrderId, ct);
            if (order is null) return Results.NotFound();
            if (!await authorization.HasPermissionAsync(order.BuyerBusinessId, Permissions.Products.ManageStock, ct))
                return Results.Forbid();
            if (order.Status != SupplierPurchaseOrderStatus.Received || order.PaymentConfirmedAtUtc.HasValue)
                return Results.Conflict(new { Error = "Only fully received and unpaid B2B purchase orders can be paid." });

            var hasActivePayment = await db.Payments.AnyAsync(x =>
                x.PurchaseOrderId == purchaseOrderId &&
                (x.Status == PaymentStatus.Pending || x.Status == PaymentStatus.Succeeded), ct);
            if (hasActivePayment)
                return Results.Conflict(new { Error = "A pending or successful payment already exists for this purchase order." });

            var buyerBusiness = await db.Businesses.FirstOrDefaultAsync(x => x.Id == order.BuyerBusinessId, ct);
            var supplierBusiness = await db.Businesses.FirstOrDefaultAsync(x => x.Id == order.SupplierBusinessId, ct);
            var branch = await db.Branches.FirstOrDefaultAsync(x =>
                x.Id == order.DestinationBranchId && x.BusinessId == order.BuyerBusinessId, ct);
            var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == order.ProductId, ct);

            if (buyerBusiness is null || supplierBusiness is null || branch is null || product is null)
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "B2B payment data is incomplete.");
            if (supplierBusiness.Status != BusinessStatus.Active ||
                string.IsNullOrWhiteSpace(supplierBusiness.IyzicoSubMerchantKey) ||
                !string.Equals(supplierBusiness.IyzicoSubMerchantStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                return Results.Conflict(new { Error = "The supplier must have an active iyzico sub-merchant account before payment." });

            if (!Enum.TryParse<Currency>(order.Currency, true, out var currency))
                return Results.Conflict(new { Error = "The purchase order currency is not supported by the payment provider." });

            var user = await users.GetByIdAsync(currentUser.UserId, ct);
            if (user is null || string.IsNullOrWhiteSpace(user.EncryptedIdentityNumber))
                return Results.Conflict(new { Error = "The current user must complete identity verification before B2B payment." });

            string identityNumber;
            try
            {
                identityNumber = identityProtector.Unprotect(user.EncryptedIdentityNumber);
            }
            catch
            {
                return Results.Conflict(new { Error = "The current user's identity information could not be verified." });
            }

            var buyerName = buyerBusiness.MerchantDetails.RepresentativeFullName
                ?? buyerBusiness.MerchantDetails.LegalName;
            var nameParts = buyerName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (nameParts.Length == 0)
                return Results.Conflict(new { Error = "Buyer legal contact details are incomplete." });

            var buyerFirstName = nameParts.Length > 1 ? string.Join(' ', nameParts[..^1]) : nameParts[0];
            var buyerSurname = nameParts.Length > 1 ? nameParts[^1] : nameParts[0];

            var callbackBase = configuration["Payments:B2BPurchaseOrderCallbackUrl"];
            if (string.IsNullOrWhiteSpace(callbackBase) ||
                !Uri.TryCreate(callbackBase, UriKind.Absolute, out var callbackUri) ||
                callbackUri.Scheme != Uri.UriSchemeHttps &&
                !(environment.IsDevelopment() && configuration.GetValue<bool>("Payments:AllowHttpCallbacksInDevelopment")))
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B payment callback is not configured with a secure URL.");

            var paymentResult = Payment.CreateForPurchaseOrder(
                purchaseOrderId,
                Money.Create(order.ReceivedAmount, currency),
                PaymentMethod.Card,
                order.CommissionRateSnapshot);
            if (paymentResult.IsFailure)
                return Results.BadRequest(new { Error = paymentResult.Error.Description });

            var payment = paymentResult.Value;
            if (payment is null)
                return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "B2B payment could not be created.");
            db.Payments.Add(payment);

            // Reserve this purchase order payment in SQL Server before calling
            // iyzico. The filtered unique index arbitrates parallel checkout requests.
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                var winningPaymentExists = await db.Payments.AsNoTracking().AnyAsync(x =>
                    x.PurchaseOrderId == purchaseOrderId &&
                    (x.Status == PaymentStatus.Pending || x.Status == PaymentStatus.Succeeded), ct);

                if (winningPaymentExists)
                    return Results.Conflict(new { Error = "A pending or successful payment already exists for this purchase order." });

                throw;
            }

            var callbackUrl = $"{callbackBase.TrimEnd('/')}?paymentId={payment.Id.Value}";
            var buyer = new PaymentBuyer(
                currentUser.UserId.Value,
                buyerFirstName,
                buyerSurname,
                buyerBusiness.MerchantDetails.Email,
                buyerBusiness.MerchantDetails.PhoneNumber,
                identityNumber);
            var merchant = new PaymentGatewayMerchant(
                supplierBusiness.IyzicoSubMerchantKey!,
                order.CommissionRateSnapshot);
            var address = new PaymentGatewayAddress(
                buyerBusiness.MerchantDetails.LegalName,
                branch.PhoneNumber,
                branch.Address,
                branch.City,
                branch.District,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                branch.Latitude,
                branch.Longitude);
            var items = new[]
            {
                new PaymentGatewayItem(
                    order.ProductId.Value,
                    product.Name.Value,
                    order.UnitPriceSnapshot,
                    order.ReceivedUnits)
            };

            var gatewayResult = await gateway.CreatePaymentAsync(
                new PaymentGatewayRequest(
                    payment.Id.Value,
                    null,
                    null,
                    PaymentGatewayPaymentType.B2BPurchaseOrder,
                    payment.Amount.Amount,
                    payment.Amount.Currency.ToString(),
                    callbackUrl,
                    buyer,
                    merchant,
                    address,
                    items,
                    purchaseOrderId),
                ct);

            if (gatewayResult.CreationStatus == PaymentCreationStatus.Failed)
            {
                payment.MarkAsFailed();
                await db.SaveChangesAsync(ct);
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                    title: "iyzico rejected B2B checkout initialization.");
            }

            if (string.IsNullOrWhiteSpace(gatewayResult.CheckoutToken))
            {
                // Unknown means the provider may have created a checkout even
                // though its response/token was lost. Keep the reservation Pending.
                if (gatewayResult.CreationStatus == PaymentCreationStatus.Unknown)
                    return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                        title: "B2B checkout initialization is unknown. Reconcile this payment before retrying.");

                payment.MarkAsFailed();
                await db.SaveChangesAsync(ct);
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                    title: "iyzico did not return a checkout token.");
            }

            var session = payment.SetCheckoutSession(gatewayResult.CheckoutToken, DateTime.UtcNow.AddMinutes(20));
            if (session.IsFailure)
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: "Could not persist the B2B checkout session.");

            await db.SaveChangesAsync(ct);

            if (gatewayResult.CreationStatus == PaymentCreationStatus.Unknown ||
                string.IsNullOrWhiteSpace(gatewayResult.PaymentUrl))
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B checkout initialization is not yet confirmed. Do not create another payment until its status is checked.");

            return Results.Ok(new
            {
                PaymentId = payment.Id.Value,
                PurchaseOrderId = purchaseOrderId,
                Amount = payment.Amount.Amount,
                Currency = payment.Amount.Currency.ToString(),
                PaymentUrl = gatewayResult.PaymentUrl
            });
        })
        .RequireAuthorization()
        .WithName("CreateB2BPurchaseOrderCheckout")
        .WithTags("B2B Procurement");

        app.MapB2BPurchaseOrderPaymentCallbackEndpoint();
        return app;
    }

    public static IEndpointRouteBuilder MapB2BPurchaseOrderPaymentCallbackEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payments/b2b-purchase-orders/checkout-callback", async (
            HttpRequest request,
            IBusinessDbContext db,
            IPaymentGateway gateway,
            IConfiguration configuration,
            IHostEnvironment environment,
            CancellationToken ct) =>
        {
            if (!request.HasFormContentType)
                return Results.BadRequest("Invalid iyzico callback content type.");

            var token = request.Form["token"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(token) ||
                !Guid.TryParse(request.Query["paymentId"].FirstOrDefault(), out var paymentId))
                return Results.BadRequest("A valid checkout token and payment ID are required.");

            // Do not track this pre-verification snapshot. The transaction
            // below must load fresh payment state after another callback may
            // already have committed.
            var payment = await db.Payments.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);
            var payment = await db.Payments.FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);
            if (payment?.PurchaseOrderId is null ||
                !string.Equals(payment.CheckoutToken, token, StringComparison.Ordinal))
                return Results.BadRequest("B2B payment reference or checkout token does not match.");

            var returnUrl = configuration["Payments:B2BPurchaseOrderReturnUrl"];
            if (string.IsNullOrWhiteSpace(returnUrl) ||
                !Uri.TryCreate(returnUrl, UriKind.Absolute, out var returnUri) ||
                (returnUri.Scheme != Uri.UriSchemeHttps &&
                 !(environment.IsDevelopment() &&
                   configuration.GetValue<bool>("Payments:AllowHttpCallbacksInDevelopment"))))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B payment return URL is not configured with a secure absolute URL.");
            }

            var separator = returnUrl.Contains('?') ? "&" : "?";

            if (payment.Status == PaymentStatus.Succeeded)
                return Results.Redirect($"{returnUrl}{separator}paymentStatus=success&purchaseOrderId={payment.PurchaseOrderId}");

            if (payment.Status != PaymentStatus.Pending)
                return Results.Redirect($"{returnUrl}{separator}paymentStatus=failed&purchaseOrderId={payment.PurchaseOrderId}");

            var checkout = await gateway.GetCheckoutResultAsync(token, ct);
            if (checkout.VerificationStatus == PaymentVerificationStatus.Failed)
            {
                try
                {
                    await db.ExecuteInSerializableTransactionAsync(async tokenCt =>
                    {
                        var trackedPayment = await db.Payments
                            .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), tokenCt)
                            ?? throw new InvalidOperationException("Payment no longer exists.");

                        if (trackedPayment.Status == PaymentStatus.Failed)
                            return;

                        if (trackedPayment.Status != PaymentStatus.Pending)
                            throw new InvalidOperationException("Payment is no longer pending.");

                        trackedPayment.MarkAsFailed();
                        await db.SaveChangesAsync(tokenCt);
                    }, ct);
                }
                catch (DbUpdateConcurrencyException)
                {
                    var persistedPayment = await db.Payments.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);

                    if (persistedPayment?.Status != PaymentStatus.Failed)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status503ServiceUnavailable,
                            title: "B2B payment failure confirmation is being processed. Retry the callback or check payment status.");
                    }
                }
                catch (ConcurrencyException)
                {
                    var persistedPayment = await db.Payments.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);

                    if (persistedPayment?.Status != PaymentStatus.Failed)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status503ServiceUnavailable,
                            title: "B2B payment failure confirmation is being processed. Retry the callback or check payment status.");
                    }
                }
                catch (InvalidOperationException)
                {
                    var persistedPayment = await db.Payments.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);

                    if (persistedPayment?.Status != PaymentStatus.Failed)
                        return Results.Conflict(new { Error = "B2B payment state changed during failure confirmation." });
                }

                return Results.Redirect($"{returnUrl}{separator}paymentStatus=failed&purchaseOrderId={payment.PurchaseOrderId}");
            }

            if (checkout.VerificationStatus != PaymentVerificationStatus.Succeeded ||
                string.IsNullOrWhiteSpace(checkout.PaymentId))
                return Results.Redirect($"{returnUrl}{separator}paymentStatus=pending&purchaseOrderId={payment.PurchaseOrderId}");

            var purchaseOrder = await db.SupplierPurchaseOrders
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == payment.PurchaseOrderId.Value, ct);
            if (purchaseOrder is null)
                return Results.BadRequest("The B2B purchase order was not found.");

            if (!string.Equals(checkout.ConversationId, payment.Id.Value.ToString(), StringComparison.Ordinal) ||
                !string.Equals(checkout.BasketId, purchaseOrder.Id.ToString(), StringComparison.Ordinal) ||
                !decimal.TryParse(checkout.Price, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) ||
                !decimal.TryParse(checkout.PaidPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var paidPrice) ||
                decimal.Round(price, 2) != decimal.Round(payment.Amount.Amount, 2) ||
                decimal.Round(paidPrice, 2) != decimal.Round(payment.Amount.Amount, 2) ||
                !string.Equals(checkout.Currency, payment.Amount.Currency.ToString(), StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest("The verified iyzico payment references, amount or currency do not match the purchase order.");

            try
            {
                await db.ExecuteInSerializableTransactionAsync(async tokenCt =>
                {
                    var trackedPayment = await db.Payments.FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), tokenCt)
                        ?? throw new InvalidOperationException("Payment no longer exists.");
                    var trackedOrder = await db.SupplierPurchaseOrders.FirstOrDefaultAsync(x => x.Id == purchaseOrder.Id, tokenCt)
                        ?? throw new InvalidOperationException("Purchase order no longer exists.");

                    if (trackedPayment.Status == PaymentStatus.Succeeded)
                        return;
                    if (trackedPayment.Status != PaymentStatus.Pending)
                        throw new InvalidOperationException("Payment is no longer pending.");

                    var marked = trackedPayment.MarkAsSucceeded("iyzico", checkout.PaymentId!);
                    if (marked.IsFailure)
                        throw new InvalidOperationException(marked.Error.Description);

                    trackedOrder.ConfirmPayment(DateTime.UtcNow);

                    var idempotencyKey = $"B2B:SUPPLIER-PO:{trackedOrder.Id:N}";
                    var alreadyPosted = await db.PlatformRevenueLedgerEntries
                        .AnyAsync(x => x.IdempotencyKey == idempotencyKey, tokenCt);
                    if (!alreadyPosted && trackedOrder.PlatformCommissionAmount > 0)
                    {
                        db.PlatformRevenueLedgerEntries.Add(
                            PlatformRevenueLedgerEntry.Recognize(
                                PlatformRevenueCategory.B2BSupplierCommission,
                                "SupplierPurchaseOrder",
                                trackedOrder.Id,
                                trackedOrder.SupplierBusinessId.Value,
                                trackedOrder.ReceivedAmount,
                                trackedOrder.PlatformCommissionAmount,
                                trackedOrder.Currency,
                                idempotencyKey,
                                "iyzico",
                                checkout.PaymentId,
                                DateTime.UtcNow));
                    }

                    await db.SaveChangesAsync(tokenCt);
                }, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A concurrent callback may have committed the same payment.
                // Re-read durable state before deciding whether this callback
                // is complete or should be retried.
                var persistedPayment = await db.Payments.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);

                if (persistedPayment?.Status == PaymentStatus.Succeeded)
                    return Results.Redirect($"{returnUrl}{separator}paymentStatus=success&purchaseOrderId={payment.PurchaseOrderId}");

                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "B2B payment confirmation is being processed. Retry the callback or check payment status.");
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }

            return Results.Redirect($"{returnUrl}{separator}paymentStatus=success&purchaseOrderId={purchaseOrder.Id}");
        })
        .WithName("CompleteB2BPurchaseOrderCheckout")
        .WithTags("Payments");

        return app;
    }
}



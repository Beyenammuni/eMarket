using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.Extensions.Configuration;

namespace eMarket.Application.Sales.Payments.Commands.CreatePayment;

internal sealed class CreatePaymentCommandHandler
    : IRequestHandler<CreatePaymentCommand, Result<CreatePaymentResponse>>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IBusinessRepository _businessRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentGateway _paymentGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IConfiguration _configuration;
    private readonly IUserRepository _userRepository;
    private readonly ICustomerIdentityProtector _identityProtector;
    private readonly OrderStockReleaseService _stockReleaseService;

    public CreatePaymentCommandHandler(
        IOrderRepository orderRepository,
        IBusinessRepository businessRepository,
        IPaymentRepository paymentRepository,
        IPaymentGateway paymentGateway,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IConfiguration configuration,
        IUserRepository userRepository,
        ICustomerIdentityProtector identityProtector,
        OrderStockReleaseService stockReleaseService)
    {
        _orderRepository = orderRepository;
        _businessRepository = businessRepository;
        _paymentRepository = paymentRepository;
        _paymentGateway = paymentGateway;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _configuration = configuration;
        _userRepository = userRepository;
        _identityProtector = identityProtector;
        _stockReleaseService = stockReleaseService;
    }

    public async Task<Result<CreatePaymentResponse>> Handle(
        CreatePaymentCommand request,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(request.ReturnUrl, UriKind.Absolute, out var returnUri) ||
            (returnUri.Scheme != Uri.UriSchemeHttps &&
             returnUri.Scheme != Uri.UriSchemeHttp))
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error("Payment.InvalidReturnUrl", "Return URL must be an absolute HTTP(S) URL."));
        }

        var allowedHosts = _configuration
            .GetSection("Payments:AllowedReturnHosts")
            .Get<string[]>() ?? Array.Empty<string>();

        if (allowedHosts.Length > 0 &&
            !allowedHosts.Contains(returnUri.Host, StringComparer.OrdinalIgnoreCase))
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error("Payment.InvalidReturnUrl", "Return URL host is not allowed."));
        }

        var requestedOrder = await _orderRepository.GetByIdWithItemsAsync(
            OrderId.Create(request.OrderId),
            cancellationToken);

        if (requestedOrder is null || requestedOrder.UserId != _currentUser.UserId)
            return Result<CreatePaymentResponse>.Failure(OrderErrors.NotFound);

        var orders = requestedOrder.CheckoutId.HasValue
            ? await _orderRepository.GetByCheckoutIdWithItemsAsync(
                requestedOrder.CheckoutId.Value,
                cancellationToken)
            : new List<Order> { requestedOrder };

        if (orders.Count == 0 ||
            orders.Any(x => x.UserId != _currentUser.UserId || !x.Items.Any()))
        {
            return Result<CreatePaymentResponse>.Failure(OrderErrors.NotFound);
        }

        if (orders.Any(order => order.Status != OrderStatus.PendingPayment))
            return Result<CreatePaymentResponse>.Failure(OrderErrors.InvalidStatus);

        // Any child order ID resolves to the same parent checkout. The first
        // created child is the stable payment reference for existing APIs.
        var primaryOrder = orders[0];

        var businesses = new Dictionary<Guid, eMarket.Domain.Businesses.Entities.Business>();
        foreach (var order in orders)
        {
            var business = await _businessRepository.GetByIdAsync(
                order.BusinessId,
                cancellationToken);

            if (business is null ||
                business.Status != BusinessStatus.Active ||
                !business.IsApproved ||
                string.IsNullOrWhiteSpace(business.IyzicoSubMerchantKey) ||
                !string.Equals(
                    business.IyzicoSubMerchantStatus,
                    "SUCCESS",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Result<CreatePaymentResponse>.Failure(
                    new Error(
                        "Payment.SubMerchantNotConfigured",
                        "Every store in this checkout must have an active iyzico sub-merchant account."));
            }

            businesses[order.BusinessId.Value] = business;
        }

        var existingPayment = await _paymentRepository.GetByOrderIdAsync(
            primaryOrder.Id.Value,
            cancellationToken);

        if (existingPayment is not null)
            return Result<CreatePaymentResponse>.Failure(PaymentErrors.AlreadyExists);

        var currency = primaryOrder.Items.First().UnitPrice.Currency;
        if (orders.SelectMany(x => x.Items)
            .Any(x => x.UnitPrice.Currency != currency))
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error("Payment.MixedCurrencies", "A checkout must use one currency."));
        }

        var totalAmount = orders.Sum(x => x.TotalAmount);
        if (totalAmount <= 0)
            return Result<CreatePaymentResponse>.Failure(PaymentErrors.InvalidAmount);

        // Match iyzico's per-basket-item rounding exactly. Marketplace
        // SubMerchantPrice is rounded for every product line and shipping line,
        // so the aggregate platform commission must be the sum of those same
        // line-level differences (not a rounded percentage of each whole order).
        var snapshot = new List<CommissionSnapshotLine>();
        foreach (var order in orders)
        {
            var rate = businesses[order.BusinessId.Value].PlatformCommissionRate;
            foreach (var item in order.Items)
                snapshot.Add(CommissionSnapshotLine.Create(order.Id.Value, order.BusinessId.Value,
                    item.Id, item.ProductId.Value, item.UnitPrice.Amount * item.Quantity, rate, currency));
            if (order.ShippingFee > 0m)
                snapshot.Add(CommissionSnapshotLine.Create(order.Id.Value, order.BusinessId.Value,
                    null, order.Id.Value, order.ShippingFee, rate, currency));
        }
        var totalCommission = snapshot.Sum(x => x.CommissionAmount);

        // Keep the aggregate Payment commission compatible with the existing
        // Payment model while preserving the exact cents iyzico allocates.
        var effectiveCommissionRate = totalCommission / totalAmount * 100m;

        var paymentResult = Payment.Create(
            primaryOrder.Id.Value,
            Money.Create(totalAmount, currency),
            PaymentMethod.Card,
            effectiveCommissionRate);

        if (paymentResult.IsFailure)
            return Result<CreatePaymentResponse>.Failure(paymentResult.Error);

        var payment = paymentResult.Value!;
        var snapshotResult = payment.SetCommissionSnapshot(snapshot);
        if (snapshotResult.IsFailure)
            return Result<CreatePaymentResponse>.Failure(snapshotResult.Error);
        var callbackUrl =
            $"{_configuration["Payments:OrderCallbackUrl"]}?paymentId={payment.Id.Value}";

        var user = await _userRepository.GetByIdAsync(
            _currentUser.UserId,
            cancellationToken);

        if (user is null || string.IsNullOrWhiteSpace(user.EncryptedIdentityNumber))
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error(
                    "Payment.CustomerIdentityRequired",
                    "Please provide your identity number before payment."));
        }

        string identityNumber;
        try
        {
            identityNumber = _identityProtector.Unprotect(user.EncryptedIdentityNumber);
        }
        catch
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error(
                    "Payment.CustomerIdentityUnavailable",
                    "Customer identity could not be verified."));
        }

        var fullName = primaryOrder.DeliveryAddress.FullName.Trim();
        var nameParts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var buyerName = nameParts.Length > 1
            ? string.Join(' ', nameParts.Take(nameParts.Length - 1))
            : nameParts[0];
        var buyerSurname = nameParts.Length > 1 ? nameParts[^1] : nameParts[0];

        var buyer = new PaymentBuyer(
            _currentUser.UserId!.Value,
            buyerName,
            buyerSurname,
            _currentUser.Email ?? string.Empty,
            primaryOrder.DeliveryAddress.PhoneNumber,
            identityNumber);

        var deliveryAddress = new PaymentGatewayAddress(
            primaryOrder.DeliveryAddress.FullName,
            primaryOrder.DeliveryAddress.PhoneNumber,
            primaryOrder.DeliveryAddress.AddressLine,
            primaryOrder.DeliveryAddress.City,
            primaryOrder.DeliveryAddress.District,
            primaryOrder.DeliveryAddress.PostalCode,
            primaryOrder.DeliveryAddress.Neighborhood,
            primaryOrder.DeliveryAddress.Street,
            primaryOrder.DeliveryAddress.BuildingNumber,
            primaryOrder.DeliveryAddress.ApartmentNumber,
            primaryOrder.DeliveryAddress.Latitude,
            primaryOrder.DeliveryAddress.Longitude);

        var basketLines = new List<SnapshotBasketLine>();
        foreach (var order in orders)
        {
            var business = businesses[order.BusinessId.Value];
            foreach (var item in order.Items)
                basketLines.Add(new(order.Id.Value, order.BusinessId.Value, item.Id,
                    item.ProductId.Value, item.ProductName, item.UnitPrice.Amount,
                    item.Quantity, item.UnitPrice.Currency, business.IyzicoSubMerchantKey!));
            if (order.ShippingFee > 0m)
                basketLines.Add(new(order.Id.Value, order.BusinessId.Value, null,
                    order.Id.Value, $"Delivery - {business.Name.Value}", order.ShippingFee,
                    1, currency, business.IyzicoSubMerchantKey!));
        }

        var allocation = SnapshotBasketAllocation.Create(payment, basketLines);
        if (allocation.IsFailure)
            return Result<CreatePaymentResponse>.Failure(allocation.Error);
        var items = allocation.Value!;
        var defaultMerchant = items[0].Merchant!;

        var gatewayRequest = new PaymentGatewayRequest(
                payment.Id.Value,
                primaryOrder.Id.Value,
                null,
                PaymentGatewayPaymentType.Order,
                payment.Amount.Amount,
                payment.Amount.Currency.ToString(),
                callbackUrl,
                buyer,
                defaultMerchant,
                deliveryAddress,
                items,
                CheckoutId: primaryOrder.CheckoutId);
        var basketValidation = OrderBasketValidation.Validate(gatewayRequest);
        if (basketValidation.IsFailure)
            return Result<CreatePaymentResponse>.Failure(basketValidation.Error);

        await _paymentRepository.AddAsync(payment, cancellationToken);
        // Commit the unique OrderId payment reservation before crossing the
        // external provider boundary. Concurrent/retried requests then lose
        // against the existing unique index and cannot create a second
        // iyzico checkout session for the same checkout.
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            // A concurrent request may have committed the payment first.
            // Return a domain conflict instead of calling the provider again.
            var concurrentPayment = await _paymentRepository.GetByOrderIdAsync(
                primaryOrder.Id.Value,
                cancellationToken);

            if (concurrentPayment is not null)
                return Result<CreatePaymentResponse>.Failure(PaymentErrors.AlreadyExists);

            throw;
        }

        var gatewayResult = await _paymentGateway.CreatePaymentAsync(gatewayRequest, cancellationToken);

        // A local rejection is not evidence of a provider rejection. Do not
        // transition the persisted payment or release stock on this result.
        if (gatewayResult.CreationStatus == PaymentCreationStatus.LocalValidationFailed)
            return Result<CreatePaymentResponse>.Failure(new Error(
                "Payment.InvalidOrderBasket", "Local order basket validation failed; provider not dispatched."));

        if (gatewayResult.CreationStatus == PaymentCreationStatus.Failed)
        {
            var failedResult = payment.MarkAsFailed();
            if (failedResult.IsFailure)
                return Result<CreatePaymentResponse>.Failure(failedResult.Error);

            var releaseResult = await _stockReleaseService.ReleaseManyAsync(
                orders,
                cancellationToken);

            if (releaseResult.IsFailure)
                return Result<CreatePaymentResponse>.Failure(releaseResult.Error);

            return Result<CreatePaymentResponse>.Failure(
                new Error("Payment.ProviderFailed", "iyzico rejected the checkout initialization."));
        }

        if (gatewayResult.CreationStatus == PaymentCreationStatus.Unknown)
        {
            if (!string.IsNullOrWhiteSpace(gatewayResult.CheckoutToken))
            {
                var unknownSessionResult = payment.SetCheckoutSession(
                    gatewayResult.CheckoutToken,
                    DateTime.UtcNow.AddMinutes(15));

                if (unknownSessionResult.IsFailure)
                    return Result<CreatePaymentResponse>.Failure(unknownSessionResult.Error);

                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return Result<CreatePaymentResponse>.Failure(
                new Error(
                    "Payment.InitializationUnknown",
                    "Payment initialization could not be confirmed. Please try again later."));
        }

        if (string.IsNullOrWhiteSpace(gatewayResult.CheckoutToken) ||
            string.IsNullOrWhiteSpace(gatewayResult.PaymentUrl))
        {
            return Result<CreatePaymentResponse>.Failure(
                new Error(
                    "Payment.InvalidProviderResponse",
                    "Payment provider returned an invalid checkout session."));
        }

        var sessionResult = payment.SetCheckoutSession(
            gatewayResult.CheckoutToken,
            DateTime.UtcNow.AddMinutes(15));

        if (sessionResult.IsFailure)
            return Result<CreatePaymentResponse>.Failure(sessionResult.Error);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CreatePaymentResponse>.Success(
            new CreatePaymentResponse(
                payment.Id.Value,
                primaryOrder.Id.Value,
                payment.Amount.Amount,
                payment.Amount.Currency.ToString(),
                gatewayResult.PaymentUrl));
    }
}

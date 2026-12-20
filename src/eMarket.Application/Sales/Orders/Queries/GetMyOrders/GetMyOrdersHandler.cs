using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Orders.Queries.GetMyOrders;

internal sealed class GetMyOrdersHandler
    : IRequestHandler<GetMyOrdersQuery, Result<List<GetMyOrdersResponse>>>
{
    private readonly IOrderRepository _orderRepository;
    private readonly ICurrentUser _currentUser;

    public GetMyOrdersHandler(
        IOrderRepository orderRepository,
        ICurrentUser currentUser)
    {
        _orderRepository = orderRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<List<GetMyOrdersResponse>>> Handle(
        GetMyOrdersQuery request,
        CancellationToken cancellationToken)
    {
        var orders = await _orderRepository.GetByUserIdAsync(
            _currentUser.UserId,
            cancellationToken);

        var response = orders
            .GroupBy(order => order.CheckoutId ?? order.Id.Value)
            .Select(group =>
            {
                var checkoutOrders = group
                    .OrderBy(order => order.Id.Value)
                    .ToList();
                var createdAt = checkoutOrders.Min(order => order.CreatedAt);

                var status = checkoutOrders.Any(x => x.Status.ToString() == "PendingPayment")
                    ? "PendingPayment"
                    : checkoutOrders.All(x => x.Status.ToString() == "Cancelled")
                        ? "Cancelled"
                        : checkoutOrders.All(x => x.Status.ToString() == "Delivered")
                            ? "Delivered"
                            : checkoutOrders.Any(x => x.Status.ToString() == "Shipped")
                                ? "Shipped"
                                : checkoutOrders.Any(x => x.Status.ToString() == "Processing")
                                    ? "Processing"
                                    : checkoutOrders.All(x => x.Status.ToString() == "Paid")
                                        ? "Paid"
                                        : checkoutOrders[0].Status.ToString();

                return new GetMyOrdersResponse(
                    checkoutOrders[0].Id.Value,
                    status,
                    createdAt,
                    checkoutOrders.Sum(x => x.TotalAmount),
                    checkoutOrders.Sum(x => x.Items.Sum(item => item.Quantity)),
                    group.Key,
                    checkoutOrders.Count);
            })
            .OrderByDescending(x => x.CreatedAt)
            .ToList();

        return Result<List<GetMyOrdersResponse>>.Success(response);
    }
}

using eMarket.Application.Catalog.Categories.Commands.UpdateCategory;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Orders.Commands.StartProcessing;

internal sealed class StartProcessingCommandHandler
    : IRequestHandler<StartProcessingCommand, Result>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBusinessContext _businessContext;

    public StartProcessingCommandHandler(
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        IBusinessContext businessContext)
    {
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _businessContext = businessContext;
    }

    public async Task<Result> Handle(
        StartProcessingCommand request,
        CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdAsync(
            OrderId.Create(request.Id),
            cancellationToken);

        if (order is null ||
            _businessContext.BusinessId is null ||
            order.BusinessId.Value != _businessContext.BusinessId.Value.Value)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        var result = order.StartProcessing();

        if (result.IsFailure)
            return result;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

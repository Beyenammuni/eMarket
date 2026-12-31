using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.RemoveStock;

public sealed record RemoveStockCommand(
    Guid Id,
    Guid BusinessId,
    Guid BranchId,
    int Quantity)
    : IRequest<Result>;

using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.CreateProductReview;

public sealed record CreateProductReviewCommand(
    Guid ProductId,
    Guid OrderId,
    int Rating,
    string? Title,
    string Comment) : IRequest<Result<Guid>>;

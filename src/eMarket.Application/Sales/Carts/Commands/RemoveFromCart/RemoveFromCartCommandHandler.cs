using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Sales.Carts;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Sales.Carts.Commands.RemoveFromCart;

internal sealed class RemoveFromCartCommandHandler
    : IRequestHandler<RemoveFromCartCommand, Result>
{
    private readonly ICartRepository _cartRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;

    public RemoveFromCartCommandHandler(
        ICartRepository cartRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser)
    {
        _cartRepository = cartRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(RemoveFromCartCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null)
            return Result.Failure(CartErrors.Unauthorized);

        var cart = await _cartRepository.GetActiveByUserAsync(userId, cancellationToken);
        if (cart is null)
            return Result.Failure(CartErrors.EmptyCart);

        var result = cart.RemoveItem(request.CartItemId);
        if (result.IsFailure)
            return result;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Identity.Entities;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Addresses.Commands;

public sealed record UpdateUserAddressCommand(
    Guid AddressId, string Title, string FullName, string PhoneNumber,
    string AddressLine, string City, string District, string PostalCode,
    string Neighborhood, string Street, string BuildingNumber,
    string ApartmentNumber, decimal? Latitude, decimal? Longitude) : IRequest<Result>;

public sealed class UpdateUserAddressCommandHandler : IRequestHandler<UpdateUserAddressCommand, Result>
{
    private readonly IUserAddressRepository _addresses;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateUserAddressCommandHandler(IUserAddressRepository addresses, ICurrentUser currentUser, IUnitOfWork unitOfWork)
    { _addresses = addresses; _currentUser = currentUser; _unitOfWork = unitOfWork; }

    public async Task<Result> Handle(UpdateUserAddressCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null) return Result.Failure(new Error("User.NotAuthenticated", "User is not authenticated."));
        var address = await _addresses.GetByIdAsync(request.AddressId, userId, cancellationToken);
        if (address is null) return Result.Failure(new Error("Address.NotFound", "Address was not found."));
        address.Update(request.Title, request.FullName, request.PhoneNumber, request.AddressLine,
            request.City, request.District, request.PostalCode, request.Neighborhood,
            request.Street, request.BuildingNumber, request.ApartmentNumber, request.Latitude, request.Longitude);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetDefaultUserAddressCommand(Guid AddressId) : IRequest<Result>;

public sealed class SetDefaultUserAddressCommandHandler : IRequestHandler<SetDefaultUserAddressCommand, Result>
{
    private readonly IUserAddressRepository _addresses;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public SetDefaultUserAddressCommandHandler(IUserAddressRepository addresses, ICurrentUser currentUser, IUnitOfWork unitOfWork)
    { _addresses = addresses; _currentUser = currentUser; _unitOfWork = unitOfWork; }

    public async Task<Result> Handle(SetDefaultUserAddressCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null) return Result.Failure(new Error("User.NotAuthenticated", "User is not authenticated."));
        await _unitOfWork.ExecuteInSerializableTransactionAsync(async ct =>
        {
            var addresses = await _addresses.GetByUserIdForUpdateAsync(userId, ct);
            var selected = addresses.FirstOrDefault(x => x.Id == request.AddressId);
            if (selected is null) throw new AddressNotFoundException();
            foreach (var address in addresses) address.SetDefault(address.Id == selected.Id);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteUserAddressCommand(Guid AddressId) : IRequest<Result>;

public sealed class DeleteUserAddressCommandHandler : IRequestHandler<DeleteUserAddressCommand, Result>
{
    private readonly IUserAddressRepository _addresses;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteUserAddressCommandHandler(IUserAddressRepository addresses, ICurrentUser currentUser, IUnitOfWork unitOfWork)
    { _addresses = addresses; _currentUser = currentUser; _unitOfWork = unitOfWork; }

    public async Task<Result> Handle(DeleteUserAddressCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null) return Result.Failure(new Error("User.NotAuthenticated", "User is not authenticated."));
        var address = await _addresses.GetByIdAsync(request.AddressId, userId, cancellationToken);
        if (address is null) return Result.Failure(new Error("Address.NotFound", "Address was not found."));
        await _unitOfWork.ExecuteInSerializableTransactionAsync(async ct =>
        {
            var addresses = await _addresses.GetByUserIdForUpdateAsync(userId, ct);
            var target = addresses.FirstOrDefault(x => x.Id == request.AddressId);
            if (target is null) throw new AddressNotFoundException();
            var wasDefault = target.IsDefault;
            _addresses.Remove(target);
            if (wasDefault)
            {
                var replacement = addresses.FirstOrDefault(x => x.Id != target.Id);
                replacement?.SetDefault(true);
            }
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return Result.Success();
    }
}

public sealed class AddressNotFoundException : Exception;

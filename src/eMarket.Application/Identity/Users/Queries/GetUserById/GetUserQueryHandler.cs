using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.SharedKernel.Constants;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Users.Queries.GetUserById;

internal sealed class GetUserQueryHandler
    : IRequestHandler<GetUserQuery, Result<GetUserResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUser _currentUser;

    public GetUserQueryHandler(
        IUserRepository userRepository,
        ICurrentUser currentUser)
    {
        _userRepository = userRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<GetUserResponse>> Handle(
        GetUserQuery request,
        CancellationToken cancellationToken)
    {
        var isSelf = _currentUser.UserId?.Value == request.UserId;
        var isAdministrator =
            _currentUser.IsInRole(Roles.Admin) ||
            _currentUser.IsInRole(Roles.SuperAdmin);

        if (!isSelf && !isAdministrator)
        {
            return Result<GetUserResponse>.Failure(
                new Error("User.Forbidden", "You are not allowed to view this user's details."));
        }

        var userIdResult = eMarket.Domain.Identity.UserId.Create(request.UserId);
        var user = await _userRepository.GetByIdAsync(userIdResult, cancellationToken);

        if (user is null)
        {
            return Result<GetUserResponse>.Failure(
                new Error("User.NotFound", "User was not found."));
        }

        return Result<GetUserResponse>.Success(
            new GetUserResponse(
                user.Id.Value,
                user.FullName.Full,
                user.Email.Value,
                user.Username));
    }
}

using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.SharedKernel.Constants;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Users.GetUsers;

internal sealed class GetUsersQueryHandler
    : IRequestHandler<GetUsersQuery, Result<List<GetUsersResponse>>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUser _currentUser;

    public GetUsersQueryHandler(
        IUserRepository userRepository,
        ICurrentUser currentUser)
    {
        _userRepository = userRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<List<GetUsersResponse>>> Handle(
        GetUsersQuery request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsInRole(Roles.Admin) &&
            !_currentUser.IsInRole(Roles.SuperAdmin))
        {
            return Result<List<GetUsersResponse>>.Failure(
                new Error("User.Forbidden", "Administrator access is required."));
        }

        var users = await _userRepository.ListAsync(cancellationToken);

        var response = users
            .Select(user => new GetUsersResponse(
                user.Id.Value,
                user.FullName.Full,
                user.Email.Value,
                user.Username))
            .ToList();

        return Result<List<GetUsersResponse>>.Success(response);
    }
}

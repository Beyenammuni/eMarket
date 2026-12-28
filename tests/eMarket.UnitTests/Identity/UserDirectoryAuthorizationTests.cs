using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Identity.Users.GetUsers;
using eMarket.Application.Identity.Users.Queries.GetUserById;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Constants;

namespace eMarket.UnitTests.Identity;

public sealed class UserDirectoryAuthorizationTests
{
    [Theory]
    [InlineData(Roles.Customer)]
    [InlineData(Roles.Seller)]
    public async Task Non_administrators_cannot_list_users(string role)
    {
        var handler = new GetUsersQueryHandler(
            new EmptyUserRepository(),
            new FakeCurrentUser(UserId.New(), role));

        var result = await handler.Handle(new GetUsersQuery(), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("User.Forbidden", result.Error.Code);
    }

    [Theory]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.SuperAdmin)]
    public async Task Administrators_can_list_users(string role)
    {
        var handler = new GetUsersQueryHandler(
            new EmptyUserRepository(),
            new FakeCurrentUser(UserId.New(), role));

        var result = await handler.Handle(new GetUsersQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task Customer_cannot_retrieve_another_users_details()
    {
        var handler = new GetUserQueryHandler(
            new EmptyUserRepository(),
            new FakeCurrentUser(UserId.New(), Roles.Customer));

        var result = await handler.Handle(
            new GetUserQuery(Guid.NewGuid()),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("User.Forbidden", result.Error.Code);
    }

    [Fact]
    public async Task Customer_can_request_own_profile()
    {
        var ownUserId = UserId.New();
        var handler = new GetUserQueryHandler(
            new EmptyUserRepository(),
            new FakeCurrentUser(ownUserId, Roles.Customer));

        var result = await handler.Handle(
            new GetUserQuery(ownUserId.Value),
            CancellationToken.None);

        // The request passes authorization and reaches the repository.
        // This fake repository intentionally has no user record.
        Assert.True(result.IsFailure);
        Assert.Equal("User.NotFound", result.Error.Code);
    }

    private sealed class EmptyUserRepository : IUserRepository
    {
        public Task<User?> GetByIdAsync(
            UserId id,
            CancellationToken cancellationToken = default)
            => Task.FromResult<User?>(null);

        public Task<List<User>> ListAsync(
            CancellationToken cancellationToken = default)
            => Task.FromResult(new List<User>());
    }

    private sealed class FakeCurrentUser(UserId userId, string role) : ICurrentUser
    {
        public UserId? UserId => userId;
        public BusinessId? BusinessId => null;
        public string? Email => null;
        public bool IsAuthenticated => true;
        public IReadOnlyCollection<string> Roles => [role];
        public BusinessRole? BusinessRole => null;
        public bool IsInRole(string requestedRole) => role == requestedRole;
    }
}

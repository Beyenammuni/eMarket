using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class UserAddressRepository : IUserAddressRepository
{
    private readonly AppDbContext _context;

    public UserAddressRepository(AppDbContext context) => _context = context;

    public Task<List<UserAddress>> GetByUserIdAsync(UserId userId, CancellationToken cancellationToken = default)
        => _context.UserAddresses.AsNoTracking().Where(x => x.UserId == userId)
            .OrderByDescending(x => x.IsDefault).ThenBy(x => x.Title).ToListAsync(cancellationToken);

    public Task<List<UserAddress>> GetByUserIdForUpdateAsync(UserId userId, CancellationToken cancellationToken = default)
        => _context.UserAddresses.Where(x => x.UserId == userId)
            .OrderByDescending(x => x.IsDefault).ThenBy(x => x.Title).ToListAsync(cancellationToken);

    public Task<UserAddress?> GetByIdAsync(Guid id, UserId userId, CancellationToken cancellationToken = default)
        => _context.UserAddresses.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken);

    public Task AddAsync(UserAddress address, CancellationToken cancellationToken = default)
        => _context.UserAddresses.AddAsync(address, cancellationToken).AsTask();

    public void Remove(UserAddress address) => _context.UserAddresses.Remove(address);
}

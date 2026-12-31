using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Catalog.Products.Commands.RemoveStock;

internal sealed class RemoveStockCommandHandler
    : IRequestHandler<RemoveStockCommand, Result>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;
    private readonly IBusinessDbContext _businessDbContext;

    public RemoveStockCommandHandler(
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IBusinessAuthorization authorization,
        IBusinessDbContext businessDbContext)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _authorization = authorization;
        _businessDbContext = businessDbContext;
    }

    public async Task<Result> Handle(
        RemoveStockCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;
        if (businessId is null || request.BusinessId != businessId.Value)
            return Result.Failure(ProductErrors.BusinessRequired);

        var authorized = await _authorization.HasPermissionAsync(
            businessId, Permissions.Products.ManageStock, cancellationToken);
        if (!authorized)
            return Result.Failure(ProductErrors.Forbidden);

        var productId = ProductId.Create(request.Id);
        var product = await _productRepository.GetByIdAsync(
            productId, businessId, cancellationToken);
        if (product is null)
            return Result.Failure(ProductErrors.NotFound);

        var branchId = BranchId.Create(request.BranchId);
        var branch = await _businessDbContext.Branches.FirstOrDefaultAsync(
            item => item.Id == branchId &&
                    item.BusinessId == businessId &&
                    item.IsActive,
            cancellationToken);
        if (branch is null)
            return Result.Failure(new Error(
                "Inventory.BranchNotFound",
                "The selected active branch does not belong to this business."));

        if (request.Quantity <= 0)
            return Result.Failure(ProductErrors.InvalidStock);

        var inventory = await _businessDbContext.BranchInventories
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.BranchId == branchId &&
                item.ProductId == productId &&
                item.VariantId == null,
                cancellationToken);
        if (inventory is null || request.Quantity > inventory.AvailableQuantity)
            return Result.Failure(ProductErrors.InvalidStock);

        try
        {
            await _businessDbContext.ExecuteInSerializableTransactionAsync(
                async ct =>
                {
                var currentInventory = await _businessDbContext.BranchInventories
                    .FirstOrDefaultAsync(item =>
                        item.BranchId == branchId &&
                        item.ProductId == productId &&
                        item.VariantId == null,
                        ct);
                if (currentInventory is null ||
                    request.Quantity > currentInventory.AvailableQuantity)
                    throw new InvalidOperationException("Insufficient available stock.");

                var lots = await _businessDbContext.InventoryLots
                    .Where(lot =>
                        lot.BranchId == branchId &&
                        lot.ProductId == productId &&
                        lot.VariantId == null)
                    .OrderBy(lot => lot.ExpiryDate ?? DateOnly.MaxValue)
                    .ThenBy(lot => lot.ReceivedAtUtc)
                    .ToListAsync(ct);

                var trackedAvailable = lots.Sum(lot => lot.AvailableQuantity);
                var legacyAvailable = Math.Max(
                    0, currentInventory.AvailableQuantity - trackedAvailable);
                var remainingToRemove = Math.Max(
                    0, request.Quantity - legacyAvailable);

                foreach (var lot in lots)
                {
                    if (remainingToRemove == 0)
                        break;

                    var quantity = Math.Min(
                        remainingToRemove, lot.AvailableQuantity);
                    if (quantity <= 0)
                        continue;

                    lot.RemoveAvailableQuantity(quantity, DateTime.UtcNow);
                    remainingToRemove -= quantity;
                }

                if (remainingToRemove > 0)
                    throw new InvalidOperationException(
                        "Lot quantities do not reconcile with branch inventory.");

                currentInventory.DecreaseStock(request.Quantity);
                    await _unitOfWork.SaveChangesAsync(ct);
                },
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Result.Failure(ProductErrors.InvalidStock);
        }

        return Result.Success();
    }
}

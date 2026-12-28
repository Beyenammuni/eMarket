using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Catalog.Products.Commands.AddStock;

internal sealed class AddStockCommandHandler
    : IRequestHandler<AddStockCommand, Result>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;
    private readonly IBusinessDbContext _businessDbContext;

    public AddStockCommandHandler(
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
        AddStockCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;
        if (businessId is null || request.BusinessId != businessId.Value.Value)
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

        if (request.Quantity <= 0)
            return Result.Failure(ProductErrors.InvalidStock);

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

        await _businessDbContext.ExecuteInSerializableTransactionAsync(
            async ct =>
            {
                var inventory = await _businessDbContext.BranchInventories
                    .FirstOrDefaultAsync(item =>
                        item.BranchId == branchId &&
                        item.ProductId == productId &&
                        item.VariantId == null,
                        ct);

                if (inventory is null)
                {
                    _businessDbContext.BranchInventories.Add(
                        BranchInventory.Create(
                            branchId, productId, null, request.Quantity));
                }
                else
                {
                    inventory.IncreaseStock(request.Quantity);
                }

                await _unitOfWork.SaveChangesAsync(ct);
            },
            cancellationToken);

        return Result.Success();
    }
}

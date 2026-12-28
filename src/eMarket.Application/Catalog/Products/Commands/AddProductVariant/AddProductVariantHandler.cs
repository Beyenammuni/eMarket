
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Inventory.Entities;
using Microsoft.EntityFrameworkCore;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.AddProductVariant;

internal sealed class AddProductVariantHandler
    : IRequestHandler<AddProductVariantCommand, Result<Guid>>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;
    private readonly IBusinessDbContext _businessDbContext;

    public AddProductVariantHandler(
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

    public async Task<Result<Guid>> Handle(
        AddProductVariantCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;

        if (businessId is null)
        {
            return Result<Guid>.Failure(
                ProductErrors.BusinessRequired);
        }

        var authorized =
            await _authorization.HasPermissionAsync(
                businessId,
                Permissions.Products.Update,
                cancellationToken);

        if (!authorized)
        {
            return Result<Guid>.Failure(
                ProductErrors.Forbidden);
        }

        var product = await _productRepository.GetByIdAsync(
            ProductId.Create(request.ProductId),
            businessId,
            cancellationToken);

        if (product is null)
        {
            return Result<Guid>.Failure(
                ProductErrors.NotFound);
        }

        if (request.StockQuantity < 0)
        {
            return Result<Guid>.Failure(ProductErrors.InvalidStock);
        }

        if (request.StockQuantity > 0)
        {
            var canManageStock = await _authorization.HasPermissionAsync(
                businessId,
                Permissions.Products.ManageStock,
                cancellationToken);
            if (!canManageStock)
                return Result<Guid>.Failure(ProductErrors.Forbidden);
        }

        var mainBranch = await _businessDbContext.Branches
            .FirstOrDefaultAsync(
                branch => branch.BusinessId == businessId &&
                          branch.IsMain &&
                          branch.IsActive,
                cancellationToken);
        if (mainBranch is null)
        {
            return Result<Guid>.Failure(new Error(
                "Inventory.MainBranchRequired",
                "An active main branch is required before adding a variant."));
        }

        // Variant.StockQuantity remains a legacy field. New sellable stock
        // is stored only in the branch inventory record.
        var variant = ProductVariant.Create(
            product.Id,
            request.Name,
            request.Sku,
            request.Price,
            0);

        var addResult = product.AddVariant(variant);

        if (addResult.IsFailure)
        {
            return Result<Guid>.Failure(addResult.Error);
        }

        await _businessDbContext.ExecuteInSerializableTransactionAsync(
            async ct =>
            {
                _businessDbContext.BranchInventories.Add(
                    BranchInventory.Create(
                        mainBranch.Id,
                        product.Id,
                        variant.Id,
                        request.StockQuantity));

                await _unitOfWork.SaveChangesAsync(ct);
            },
            cancellationToken);

        return Result<Guid>.Success(variant.Id);
    }
}

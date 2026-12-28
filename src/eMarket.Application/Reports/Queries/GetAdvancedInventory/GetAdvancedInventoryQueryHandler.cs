using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Catalog.Products.Queries.GetAdvancedInventory;

public sealed class GetAdvancedInventoryQueryHandler
    : IRequestHandler<GetAdvancedInventoryQuery, Result<AdvancedInventoryResponse>>
{
    private const int LowStockThreshold = 5;

    private readonly IReportsDbContext _dbContext;
    private readonly ISellerPlanFeatureService _featureService;

    public GetAdvancedInventoryQueryHandler(
        IReportsDbContext dbContext,
        ISellerPlanFeatureService featureService)
    {
        _dbContext = dbContext;
        _featureService = featureService;
    }

    public async Task<Result<AdvancedInventoryResponse>> Handle(
        GetAdvancedInventoryQuery request,
        CancellationToken cancellationToken)
    {
        if (request.BusinessId == Guid.Empty ||
            request.Page < 1 ||
            request.PageSize < 1 ||
            request.PageSize > 100)
        {
            return Result<AdvancedInventoryResponse>.Failure(
                new Error(
                    "Inventory.InvalidRequest",
                    "The business ID or pagination values are invalid."));
        }

        var hasFeature = await _featureService.HasFeatureAsync(
            request.BusinessId,
            SellerPlanFeatureCodes.Inventory.AdvancedManagement,
            cancellationToken);

        if (!hasFeature)
        {
            return Result<AdvancedInventoryResponse>.Failure(
                new Error(
                    "Inventory.ProFeatureRequired",
                    "This feature requires a PRO subscription."));
        }

        var businessId = BusinessId.Create(request.BusinessId);

        var products = _dbContext.Products
            .AsNoTracking()
            .Where(product =>
                product.BusinessId == businessId &&
                !product.IsDeleted);

        var totalProducts = await products.CountAsync(
            cancellationToken);

        var outOfStockCount = await products
            .CountAsync(
                product => product.StockQuantity == 0,
                cancellationToken);

        var lowStockCount = await products
            .CountAsync(
                product =>
                    product.StockQuantity > 0 &&
                    product.StockQuantity <= LowStockThreshold,
                cancellationToken);

        var totalInventoryValue = await products
            .SumAsync(
                product =>
                    product.Price.Amount * product.StockQuantity,
                cancellationToken);

        var availableInventory = _dbContext.BranchInventories
            .AsNoTracking()
            .Where(inventory =>
                inventory.VariantId == null &&
                _dbContext.Branches.Any(branch =>
                    branch.Id == inventory.BranchId &&
                    branch.BusinessId == businessId &&
                    branch.IsActive));

        var productsWithStock = products.Select(product => new
        {
            Product = product,
            StockQuantity = availableInventory
                .Where(inventory => inventory.ProductId == product.Id)
                .Sum(inventory => (int?)(inventory.Quantity - inventory.ReservedQuantity)) ?? 0
        });

        var outOfStockCount = await productsWithStock
            .CountAsync(item => item.StockQuantity == 0, cancellationToken);

        var lowStockCount = await productsWithStock
            .CountAsync(item =>
                item.StockQuantity > 0 &&
                item.StockQuantity <= LowStockThreshold,
                cancellationToken);

        var totalInventoryValue = await productsWithStock
            .SumAsync(item => item.Product.Price.Amount * item.StockQuantity,
                cancellationToken);

        var totalCount = totalProducts;

        var items = await productsWithStock
            .OrderBy(item => item.StockQuantity)
            .ThenBy(item => item.Product.Name)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(item => new InventoryProductItem(
                (string)(object)item.Product.Name,
                (string)(object)item.Product.Sku,
                item.StockQuantity,
                item.Product.Price.Amount,
                item.Product.Price.Amount * item.StockQuantity))
            .ToListAsync(cancellationToken);

        var response = new AdvancedInventoryResponse(
            totalProducts,
            outOfStockCount,
            lowStockCount,
            totalInventoryValue,
            request.Page,
            request.PageSize,
            totalCount,
            items);

        return Result<AdvancedInventoryResponse>.Success(response);
    }
}

using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using Microsoft.EntityFrameworkCore;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.SharedKernel.Results;
using MediatR;
using static eMarket.Application.Common.Authorization.Permissions;

namespace eMarket.Application.Catalog.Products.Commands.CreateProduct;

internal sealed class CreateProductCommandHandler
    : IRequestHandler<
        CreateProductCommand,
        Result<CreateProductResponse>>
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;
    private readonly IBusinessDbContext _businessDbContext;
    private readonly ISellerPlanUsageLimitService _usageLimitService;

    public CreateProductCommandHandler(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IBusinessAuthorization authorization,
        IBusinessDbContext businessDbContext,
        ISellerPlanUsageLimitService usageLimitService)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _authorization = authorization;
        _businessDbContext = businessDbContext;
        _usageLimitService = usageLimitService;
    }

    public async Task<Result<CreateProductResponse>> Handle(
        CreateProductCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;

        if (businessId is null)
        {
            return Result<CreateProductResponse>.Failure(
                ProductErrors.BusinessRequired);
        }

        var authorized =
            await _authorization.HasPermissionAsync(
                businessId,
                Permissions.Products.Create,
                cancellationToken);

        if (!authorized)
        {
            return Result<CreateProductResponse>.Failure(
                ProductErrors.Forbidden);
        }

        var limits = await _usageLimitService.GetLimitsAsync(
            businessId.Value, cancellationToken);
        var currentProductCount = await _businessDbContext.Products
            .CountAsync(x => x.BusinessId == businessId &&
                x.Status == ProductStatus.Active && !x.IsDeleted, cancellationToken);
        if (currentProductCount >= limits.MaxProducts)
        {
            return Result<CreateProductResponse>.Failure(new Error(
                "SellerPlan.ProductLimitReached",
                $"Your current plan allows up to {limits.MaxProducts} active catalog products. Upgrade your plan to add another product."));
        }

        var categoryId = CategoryId.Create(request.CategoryId);
        var category = await _categoryRepository.GetByIdAsync(
            categoryId, businessId, cancellationToken);
        if (category is null || category.Status != CategoryStatus.Active)
        {
            return Result<CreateProductResponse>.Failure(ProductErrors.CategoryNotFound);
        }

        var name =
            ProductName.Create(request.Name);

        var description =
            ProductDescription.Create(request.Description);

        var price =
            Money.Create(request.Price, default);

        var sku =
            Sku.Create(request.Sku);

        var exists = await _productRepository.ExistsAsync(
            businessId,
            name,
            null,
            cancellationToken);

        if (exists)
        {
            return Result<CreateProductResponse>.Failure(
                ProductErrors.AlreadyExists);
        }

        var productResult = Product.Create(
            businessId,
            categoryId,
            name,
            description,
            price,
            sku,
            request.ImageUrl);

        if (productResult.IsFailure)
        {
            return Result<CreateProductResponse>.Failure(
                productResult.Error);
        }

        var product = productResult.Value;

        var imageUrls = request.ImageUrls?.Count > 0
            ? request.ImageUrls
            : string.IsNullOrWhiteSpace(request.ImageUrl)
                ? Array.Empty<string>()
                : new[] { request.ImageUrl };
        var imagesResult = product.SetImages(imageUrls!);
        if (imagesResult.IsFailure)
            return Result<CreateProductResponse>.Failure(imagesResult.Error);

        if (request.PackageNetAmount.HasValue || request.PackageUnit.HasValue ||
            request.PackageUnitsPerPackage.HasValue || request.EdibleFraction.HasValue)
        {
            if (!request.PackageNetAmount.HasValue || !request.PackageUnit.HasValue)
                return Result<CreateProductResponse>.Failure(ProductErrors.InvalidPackage);
            try
            {
                product.SetPackage(ProductPackage.Create(
                    request.PackageNetAmount.Value,
                    request.PackageUnit.Value,
                    request.PackageUnitsPerPackage ?? 1,
                    request.EdibleFraction));
            }
            catch (ArgumentException)
            {
                return Result<CreateProductResponse>.Failure(ProductErrors.InvalidPackage);
            }
        }

        await _productRepository.AddAsync(
            product,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return Result<CreateProductResponse>.Success(
            new CreateProductResponse(
                product.Id.Value,
                product.Name.Value,
                product.Description.Value,
                product.Price.Amount,
                product.Price.Currency,
                product.Sku.Value,
                product.ImageUrl.ToString()
                ));
    }
}

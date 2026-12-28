using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Categories;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.UpdateProduct;

internal sealed class UpdateProductCommandHandler
    : IRequestHandler<
        UpdateProductCommand,
        Result<UpdateProductResponse>>
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;

    public UpdateProductCommandHandler(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IBusinessAuthorization authorization)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _authorization = authorization;
    }

    public async Task<Result<UpdateProductResponse>> Handle(
        UpdateProductCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;

        if (businessId is null)
        {
            return Result<UpdateProductResponse>.Failure(
                ProductErrors.BusinessRequired);
        }

        var authorized =
            await _authorization.HasPermissionAsync(
                businessId,
                Permissions.Products.Update,
                cancellationToken);

        if (!authorized)
        {
            return Result<UpdateProductResponse>.Failure(
                ProductErrors.Forbidden);
        }

        var product =
            await _productRepository.GetByIdAsync(
                ProductId.Create(request.Id),
                businessId,
                cancellationToken);

        if (product is null)
        {
            return Result<UpdateProductResponse>.Failure(
                ProductErrors.NotFound);
        }

        product.Rename(
            ProductName.Create(request.Name));

        product.ChangeDescription(
            ProductDescription.Create(request.Description));

        product.ChangePrice(
     Money.Create(request.Price, request.Currency));

        var categoryId = CategoryId.Create(request.CategoryId);
        var category = await _categoryRepository.GetByIdAsync(
            categoryId, businessId, cancellationToken);
        if (category is null || category.Status != CategoryStatus.Active)
        {
            return Result<UpdateProductResponse>.Failure(ProductErrors.CategoryNotFound);
        }

        product.ChangeCategory(categoryId);

        product.ChangeSku(
            Sku.Create(request.Sku));

        product.ChangeImage(request.ImageUrl);

        if (request.ImageUrls is not null)
        {
            var imagesResult = product.SetImages(request.ImageUrls);
            if (imagesResult.IsFailure)
                return Result<UpdateProductResponse>.Failure(imagesResult.Error);
        }
        else if (!string.Equals(product.Images.FirstOrDefault()?.ImageUrl ?? product.ImageUrl,
                     request.ImageUrl,
                     StringComparison.OrdinalIgnoreCase))
        {
            var imagesResult = product.SetImages(
                string.IsNullOrWhiteSpace(request.ImageUrl)
                    ? Array.Empty<string>()
                    : new[] { request.ImageUrl });
            if (imagesResult.IsFailure)
                return Result<UpdateProductResponse>.Failure(imagesResult.Error);
        }

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return Result<UpdateProductResponse>.Success(
            new UpdateProductResponse(
                product.Id.Value,
                product.Name.Value,
                product.Description.Value,
                product.Price.Amount,
                product.Price.Currency,
                product.Sku.Value,
                product.CategoryId,
                product.ImageUrl.ToString()));
    }
}

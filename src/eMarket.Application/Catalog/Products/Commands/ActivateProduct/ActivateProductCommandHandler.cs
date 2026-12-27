using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Catalog.Products.Commands.ActivateProduct;

internal sealed class ActivateProductCommandHandler
    : IRequestHandler<ActivateProductCommand, Result>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IBusinessAuthorization _authorization;
    private readonly IBusinessDbContext _businessDbContext;
    private readonly ISellerPlanUsageLimitService _usageLimitService;

    public ActivateProductCommandHandler(
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IBusinessAuthorization authorization,
        IBusinessDbContext businessDbContext,
        ISellerPlanUsageLimitService usageLimitService)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _authorization = authorization;
        _businessDbContext = businessDbContext;
        _usageLimitService = usageLimitService;
    }

    public async Task<Result> Handle(
        ActivateProductCommand request,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;

        if (businessId is null)
        {
            return Result.Failure(
                ProductErrors.BusinessRequired);
        }

        var authorized =
            await _authorization.HasPermissionAsync(
                businessId,
                Permissions.Products.Activate,
                cancellationToken);

        if (!authorized)
        {
            return Result.Failure(
                ProductErrors.Forbidden);
        }

        var product =
            await _productRepository.GetByIdAsync(
                ProductId.Create(request.Id),
                businessId,
                cancellationToken);

        if (product is null)
        {
            return Result.Failure(
                ProductErrors.NotFound);
        }

        if (product.Status != ProductStatus.Active)
        {
            var limits = await _usageLimitService.GetLimitsAsync(
                businessId.Value, cancellationToken);
            var activeProductCount = await _businessDbContext.Products
                .CountAsync(x => x.BusinessId == businessId &&
                    x.Status == ProductStatus.Active && !x.IsDeleted, cancellationToken);
            if (activeProductCount >= limits.MaxProducts)
            {
                return Result.Failure(new Error(
                    "SellerPlan.ProductLimitReached",
                    $"Your current plan allows up to {limits.MaxProducts} active catalog products. Deactivate another product or upgrade your plan."));
            }
        }

        var result = product.Activate();

        if (result.IsFailure)
        {
            return result;
        }

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return Result.Success();
    }
}

using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.VerifyProductNutrition;

internal sealed class VerifyProductNutritionHandler
    : IRequestHandler<VerifyProductNutritionCommand, Result<bool>>
{
    private readonly IProductRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly ICatalogDbContext _dbContext;

    public VerifyProductNutritionHandler(
        IProductRepository repository,
        ICurrentUser currentUser,
        ICatalogDbContext dbContext)
    {
        _repository = repository;
        _currentUser = currentUser;
        _dbContext = dbContext;
    }

    public async Task<Result<bool>> Handle(
        VerifyProductNutritionCommand request,
        CancellationToken cancellationToken)
    {
        if (_currentUser.BusinessId is null)
        {
            return Result<bool>.Failure(
                new Error(
                    "Business.Context.Required",
                    "A business context is required."));
        }

        if (_currentUser.UserId is null)
        {
            return Result<bool>.Failure(
                new Error(
                    "User.Identity.Required",
                    "An authenticated user identity is required."));
        }

        var product = await _repository.GetByIdAsync(
            ProductId.Create(request.ProductId),
            _currentUser.BusinessId,
            cancellationToken);

        if (product is null)
            return Result<bool>.Failure(ProductErrors.NotFound);

        if (product.NutritionProfile is null)
        {
            return Result<bool>.Failure(
                ProductErrors.NutritionProfileNotFound);
        }

        product.NutritionProfile.Verify(_currentUser.UserId.Value);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}

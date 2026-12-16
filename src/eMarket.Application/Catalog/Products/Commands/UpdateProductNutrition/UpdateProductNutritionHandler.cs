
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Common;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.UpdateProductNutrition;

internal sealed class UpdateProductNutritionHandler
    : IRequestHandler<UpdateProductNutritionCommand, Result<bool>>
{
    private readonly IProductRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly ICatalogDbContext _dbContext;

    public UpdateProductNutritionHandler(
        IProductRepository repository,
        ICurrentUser currentUser,
        ICatalogDbContext dbContext)
    {
        _repository = repository;
        _currentUser = currentUser;
        _dbContext = dbContext;
    }

    public async Task<Result<bool>> Handle(
        UpdateProductNutritionCommand request,
        CancellationToken cancellationToken)
    {
        if (_currentUser.BusinessId is null)
        {
            return Result<bool>.Failure(
                new Error(
                    "Business.Context.Required",
                    "A business context is required."));
        }

        var product = await _repository.GetByIdAsync(
            ProductId.Create(request.ProductId),
            _currentUser.BusinessId,
            cancellationToken);

        if (product is null)
        {
            return Result<bool>.Failure(ProductErrors.NotFound);
        }

        var profile = product.NutritionProfile;

        if (profile is null)
        {
            return Result<bool>.Failure(
                new Error(
                    "Product.Nutrition.NotFound",
                    "Nutrition profile was not found."));
        }

        profile.Update(
            request.MeasurementBasis,
            productCategory: profile.ProductCategory,
            request.EnergyKcal,
            request.Protein,
            request.Carbohydrates,
            request.Sugars,
            request.AddedSugars,
            request.Fat,
            request.SaturatedFat,
            request.TransFat,
            request.Fiber,
            request.Salt,
            request.SodiumMg,
            request.PotassiumMg,
            request.PhosphorusMg,
            request.CholesterolMg,
            request.Ingredients,
            profile.DataSource,
            profile.FruitVegetableLegumePercentage,
            profile.ContainsNonNutritiveSweeteners,
            profile.IsWater);
        profile.MarkAsManuallyOverridden();

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}

using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Catalog.Products.Queries.GetProductById;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Common;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetProductNutrition;

internal sealed class GetProductNutritionHandler
    : IRequestHandler<GetProductNutritionQuery, Result<NutritionProfileResponse>>
{
    private readonly IProductRepository _repository;
    private readonly ICurrentUser _currentUser;

    public GetProductNutritionHandler(
        IProductRepository repository,
        ICurrentUser currentUser)
    {
        _repository = repository;
        _currentUser = currentUser;
    }

    public async Task<Result<NutritionProfileResponse>> Handle(
        GetProductNutritionQuery request,
        CancellationToken cancellationToken)
    {
        if (_currentUser.BusinessId is null)
        {
            return Result<NutritionProfileResponse>.Failure(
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
            return Result<NutritionProfileResponse>.Failure(
                ProductErrors.NotFound);
        }

        var profile = product.NutritionProfile;

        if (profile is null)
        {
            return Result<NutritionProfileResponse>.Failure(
                new Error(
                    "Product.Nutrition.NotFound",
                    "Nutrition profile was not found."));
        }

        return Result<NutritionProfileResponse>.Success(
            new NutritionProfileResponse(
                profile.MeasurementBasis,
                profile.EnergyKcal,
                profile.Protein,
                profile.Carbohydrates,
                profile.Sugars,
                profile.AddedSugars,
                profile.Fat,
                profile.SaturatedFat,
                profile.TransFat,
                profile.Fiber,
                profile.Salt,
                profile.SodiumMg,
                profile.PotassiumMg,
                profile.PhosphorusMg,
                profile.CholesterolMg,
                profile.Ingredients,
                profile.DataSource,
                profile.IsVerified,
                profile.LastVerifiedAt));
    }
}

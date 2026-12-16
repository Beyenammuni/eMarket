
using eMarket.Application.Catalog.Nutrition.Queries.AnalyzeProductNutrition;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Nutrition.Queries.AnalyzeProductNutrition;

internal sealed class AnalyzeProductNutritionHandler
    : IRequestHandler<
        AnalyzeProductNutritionQuery,
        Result<ProductNutritionAnalysisResult>>
{
    private readonly IIdentityDbContext _identityContext;
    private readonly ICurrentUser _currentUser;
    private readonly IProductRepository _productRepository;
    private readonly ProductNutritionAnalysisService _analysisService;

    public AnalyzeProductNutritionHandler(
        IIdentityDbContext identityContext,
        ICurrentUser currentUser,
        IProductRepository productRepository,
        ProductNutritionAnalysisService analysisService)
    {
        _identityContext = identityContext;
        _currentUser = currentUser;
        _productRepository = productRepository;
        _analysisService = analysisService;
    }

    public async Task<Result<ProductNutritionAnalysisResult>> Handle(
        AnalyzeProductNutritionQuery request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<ProductNutritionAnalysisResult>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var healthProfile = await _identityContext.CustomerHealthProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (healthProfile is null)
        {
            return Result<ProductNutritionAnalysisResult>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        if (!healthProfile.HasActiveConsent)
        {
            return Result<ProductNutritionAnalysisResult>.Failure(
                CustomerHealthProfileErrors.ConsentRequired);
        }

        var product = await _productRepository.GetByIdAsync(
            ProductId.Create(request.ProductId),
            cancellationToken);

        if (product is null ||
            product.IsDeleted ||
            product.Status != ProductStatus.Active)
        {
            return Result<ProductNutritionAnalysisResult>.Failure(
                ProductErrors.NotFound);
        }

        var analysis = _analysisService.Analyze(
            product,
            healthProfile);

        return Result<ProductNutritionAnalysisResult>.Success(analysis);
    }
}

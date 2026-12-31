using eMarket.Application.Nutrition.Basket;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;

public sealed record GetSmartBasketQuery : IRequest<Result<SmartBasketResponse>>;

public sealed record SmartBasketResponse(
    NutritionBasketResult Nutrition,
    IReadOnlyList<SmartBasketSafetyItem> Safety,
    IReadOnlyList<SmartBasketAvailabilityItem> Availability,
    IReadOnlyList<SmartBasketBusinessFulfillment> BusinessFulfillment,
    string AvailabilityScope,
    bool HasFoodItems,
    bool PersonalAnalysisRequiresConsent);

public sealed record SmartBasketSafetyItem(
    Guid ProductId,
    string ProductName,
    string AllergenStatus,
    IReadOnlyList<string> Conflicts,
    string DietaryStatus);

public sealed record SmartBasketAvailabilityItem(
    Guid ProductId,
    string ProductName,
    Guid? VariantId,
    SmartBasketStockStatus Status);

public sealed record SmartBasketBusinessFulfillment(
    Guid BusinessId,
    string BusinessName,
    SmartBasketStockStatus Status,
    int EligibleBranchCount);

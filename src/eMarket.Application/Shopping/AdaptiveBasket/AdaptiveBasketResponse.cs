namespace eMarket.Application.Shopping.AdaptiveBasket;

public sealed record AdaptiveBasketResponse(
    decimal Budget,
    string Currency,
    int CandidateCount,
    int CatalogTotalCount,
    IReadOnlyList<AdaptiveBasketPlan> Plans);

public sealed record AdaptiveBasketPlan(
    string Strategy,
    string Title,
    decimal Total,
    decimal RemainingBudget,
    int TotalQuantity,
    int DistinctProducts,
    int DistinctBusinesses,
    IReadOnlyList<AdaptiveBasketLine> Items,
    IReadOnlyList<string> Explanations);

public sealed record AdaptiveBasketLine(
    Guid ProductId,
    Guid BusinessId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    int AvailableStock,
    string Reason);

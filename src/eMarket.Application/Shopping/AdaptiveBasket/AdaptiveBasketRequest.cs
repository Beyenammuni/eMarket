namespace eMarket.Application.Shopping.AdaptiveBasket;

public sealed record AdaptiveBasketRequest(
    decimal Budget,
    string Currency = "TRY",
    string? SearchTerm = null,
    Guid? CategoryId = null,
    Guid? PreferredBusinessId = null,
    IReadOnlyList<Guid>? ExcludedProductIds = null,
    int CandidateLimit = 100);

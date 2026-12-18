using eMarket.Api.Common.Authorization;
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.AI.Shopping.Services;
using eMarket.Application.Shopping.AdaptiveBasket;
using eMarket.Domain.Common;
using eMarket.SharedKernel.Constants;
using Microsoft.AspNetCore.Mvc;

namespace eMarket.Api.Endpoints.Sales.Carts;

public static class AdaptiveBasketEndpoints
{
    public static IEndpointRouteBuilder MapAdaptiveBasketEndpoints(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/cart/adaptive-plans", CreatePlans)
            .WithTags("Smart Shopping")
            .RequireRoles(Roles.Customer);
        return app;
    }

    private static async Task<IResult> CreatePlans(
        [FromBody] AdaptiveBasketRequest request,
        [FromServices] ShoppingProductSearchService searchService,
        [FromServices] AdaptiveBasketOptimizer optimizer,
        CancellationToken cancellationToken)
    {
        if (request.Budget <= 0 || request.Budget > 1_000_000m)
            return Results.BadRequest(new { error = "Budget must be greater than zero and at most 1,000,000." });

        if (!Enum.TryParse<Currency>(request.Currency, true, out var currency))
            return Results.BadRequest(new { error = "Unsupported currency." });

        var limit = Math.Clamp(request.CandidateLimit, 1, 100);
        var criteria = new ShoppingProductSearchCriteria(
            SearchTerm: request.SearchTerm,
            CategoryId: request.CategoryId is null ? null : eMarket.Domain.Catalog.Categories.CategoryId.Create(request.CategoryId.Value),
            BusinessId: request.PreferredBusinessId is null ? null : eMarket.Domain.Businesses.BusinessId.Create(request.PreferredBusinessId.Value),
            Currency: currency,
            InStockOnly: true,
            SortBy: "price",
            Page: 1,
            PageSize: limit);

        var result = await searchService.SearchAsync(criteria, cancellationToken);
        var excluded = (request.ExcludedProductIds ?? []).ToHashSet();
        var candidates = result.Products.Where(x => !excluded.Contains(x.ProductId)).ToList();
        var plans = optimizer.Optimize(candidates, request.Budget);

        return Results.Ok(new AdaptiveBasketResponse(
            request.Budget, currency.ToString(), candidates.Count,
            result.TotalCount, plans));
    }
}

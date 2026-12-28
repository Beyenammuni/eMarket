using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity.Wishlist;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Identity;

public static class CustomerWishlistEndpoints
{
    public static IEndpointRouteBuilder MapCustomerWishlistEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customer/wishlist")
            .WithTags("Customer Wishlist")
            .RequireAuthorization(policy =>
                policy.RequireAssertion(context =>
                    context.User.IsInRole("Customer") &&
                    !context.User.IsInRole("Seller")));

        group.MapGet("/", GetWishlist);
        group.MapPost("/{productId:guid}", AddToWishlist);
        group.MapDelete("/{productId:guid}", RemoveFromWishlist);

        return app;
    }

    private static async Task<IResult> GetWishlist(
        [FromServices] AppDbContext db,
        [FromServices] ICurrentUser currentUser,
        [FromServices] IProductRepository productRepository,
        CancellationToken cancellationToken)
    {
        var customerId = currentUser.UserId;
        if (customerId is null)
            return Results.Unauthorized();

        var rows = await db.CustomerWishlistItems
            .AsNoTracking()
            .Where(item => item.CustomerId == customerId)
            .Join(
                db.Products.AsNoTracking(),
                item => item.ProductId,
                product => product.Id,
                (item, product) => new
                {
                    item.ProductId,
                    item.CreatedAtUtc,
                    product.BusinessId,
                    product.Name,
                    product.Description,
                    product.Price.Amount,
                    product.Price.Currency,
                    product.ImageUrl,
                    product.StockQuantity,
                    product.Status
                })
            .Join(
                db.Businesses.AsNoTracking(),
                item => item.BusinessId,
                business => business.Id,
                (item, business) => new
                {
                    item.ProductId,
                    item.CreatedAtUtc,
                    item.BusinessId,
                    BusinessName = business.Name.Value,
                    item.Name,
                    item.Description,
                    item.Amount,
                    item.Currency,
                    item.ImageUrl,
                    item.StockQuantity,
                    item.Status
                })
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var stockAvailability = await productRepository.GetStockAvailabilityAsync(
            rows.Select(item => item.ProductId).ToArray(),
            cancellationToken: cancellationToken);
        var stockByProduct = stockAvailability
            .Where(item => item.VariantId is null)
            .ToDictionary(item => item.ProductId, item => item.AvailableQuantity);

        var response = rows.Select(item => new CustomerWishlistItemResponse(
            item.ProductId.Value,
            item.BusinessId.Value,
            item.BusinessName,
            item.Name.Value,
            item.Description.Value,
            item.Amount,
            item.Currency.ToString(),
            item.ImageUrl,
            stockByProduct.GetValueOrDefault(item.ProductId.Value),
            item.Status.ToString(),
            item.CreatedAtUtc));

        return Results.Ok(response);
    }

    private static async Task<IResult> AddToWishlist(
        Guid productId,
        [FromServices] AppDbContext db,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var customerId = currentUser.UserId;
        if (customerId is null)
            return Results.Unauthorized();

        if (productId == Guid.Empty)
            return Results.BadRequest(new { message = "A valid product ID is required." });

        var productKey = ProductId.Create(productId);
        var productExists = await db.Products
            .AsNoTracking()
            .AnyAsync(
                product => product.Id == productKey &&
                           product.Status == ProductStatus.Active,
                cancellationToken);

        if (!productExists)
            return Results.NotFound(new { message = "Product is not available." });

        var alreadySaved = await db.CustomerWishlistItems
            .AnyAsync(
                item => item.CustomerId == customerId &&
                        item.ProductId == productKey,
                cancellationToken);

        if (alreadySaved)
            return Results.NoContent();

        db.CustomerWishlistItems.Add(
            CustomerWishlistItem.Create(customerId, productKey));

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveFromWishlist(
        Guid productId,
        [FromServices] AppDbContext db,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var customerId = currentUser.UserId;
        if (customerId is null)
            return Results.Unauthorized();

        var productKey = ProductId.Create(productId);
        await db.CustomerWishlistItems
            .Where(item => item.CustomerId == customerId &&
                           item.ProductId == productKey)
            .ExecuteDeleteAsync(cancellationToken);

        return Results.NoContent();
    }

    public sealed record CustomerWishlistItemResponse(
        Guid ProductId,
        Guid BusinessId,
        string BusinessName,
        string Name,
        string Description,
        decimal Price,
        string Currency,
        string? ImageUrl,
        int StockQuantity,
        string Status,
        DateTime CreatedAtUtc);
}

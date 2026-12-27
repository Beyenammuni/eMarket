using eMarket.SharedKernel.Results;
using MediatR;

using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.Nutrition;
namespace eMarket.Application.Catalog.Products.Commands.CreateProduct;


public sealed record CreateProductCommand(
    string Name,
    string Description,
    decimal Price,
    Currency Currency,
    string Sku,
    Guid CategoryId,
    string? ImageUrl,
    decimal? PackageNetAmount = null,
    PackageMeasurementUnit? PackageUnit = null,
    int? PackageUnitsPerPackage = null,
    decimal? EdibleFraction = null,
    IReadOnlyCollection<string>? ImageUrls = null)
    : IRequest<Result<CreateProductResponse>>;

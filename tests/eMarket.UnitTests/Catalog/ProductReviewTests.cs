using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.Catalog;

public sealed class ProductReviewTests
{
    [Fact]
    public void Create_Should_Create_Valid_Verified_Review()
    {
        var product = Product.Create(
            BusinessId.New(),
            CategoryId.New(),
            ProductName.Create("Coffee"),
            ProductDescription.Create("Fresh coffee"),
            Money.Create(10m, Currency.TRY),
            Sku.Create("COFFEE-01")).Value!;

        var result = ProductReview.Create(
            product.Id,
            UserId.New(),
            OrderId.New(),
            5,
            "Excellent",
            "Fresh and high quality product.");

        result.IsSuccess.Should().BeTrue();
        result.Value!.Rating.Should().Be(5);
        result.Value.Comment.Should().Be("Fresh and high quality product.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Create_Should_Reject_Rating_Outside_One_To_Five(int rating)
    {
        var result = ProductReview.Create(
            ProductId.New(),
            UserId.New(),
            OrderId.New(),
            rating,
            null,
            "A sufficiently long review.");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Create_Should_Reject_Too_Short_Comment()
    {
        var result = ProductReview.Create(
            ProductId.New(),
            UserId.New(),
            OrderId.New(),
            4,
            null,
            "Short");

        result.IsFailure.Should().BeTrue();
    }
}
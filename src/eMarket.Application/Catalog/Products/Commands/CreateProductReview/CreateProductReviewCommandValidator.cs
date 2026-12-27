using FluentValidation;

namespace eMarket.Application.Catalog.Products.Commands.CreateProductReview;

public sealed class CreateProductReviewCommandValidator : AbstractValidator<CreateProductReviewCommand>
{
    public CreateProductReviewCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Title).MaximumLength(120);
        RuleFor(x => x.Comment).NotEmpty().MinimumLength(10).MaximumLength(2000);
    }
}
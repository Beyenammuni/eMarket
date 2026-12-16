using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Commands.ManageAllergies;

public sealed record RemoveCustomerAllergyCommand(
    AllergenType Allergen)
    : IRequest<Result<bool>>;

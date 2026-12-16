using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.Allergens;

public sealed class AllergenSafetyEvaluator
{
    public AllergenSafetyResult Evaluate(
        Product product,
        CustomerHealthProfile healthProfile)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(healthProfile);

        if (!healthProfile.HasActiveConsent)
        {
            return new(AllergenSafetyStatus.ConsentRequired, []);
        }

        var customerAllergies = healthProfile.Allergies
            .Select(x => x.Allergen)
            .ToHashSet();

        var conflicts = product.Allergens
            .Where(x => customerAllergies.Contains(x.Allergen))
            .Select(x => new AllergenConflictResult(
                x.Allergen,
                x.Presence))
            .ToList();

        if (conflicts.Any(x =>
            x.Presence == AllergenPresence.Contains))
        {
            return new(
                AllergenSafetyStatus.ContainsAllergen,
                conflicts);
        }

        if (conflicts.Any(x =>
            x.Presence == AllergenPresence.MayContain))
        {
            return new(
                AllergenSafetyStatus.MayContainAllergen,
                conflicts);
        }

        if (product.AllergenInformationStatus is
            AllergenInformationStatus.Unknown or
            AllergenInformationStatus.Incomplete)
        {
            return new(
                AllergenSafetyStatus.InsufficientInformation,
                []);
        }

        return new(
            AllergenSafetyStatus.NoKnownConflict,
            []);
    }
}


using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity.Health;

using ApplicationStatus =
    eMarket.Application.Nutrition.DietaryCompatibility.DietaryCompatibilityStatus;

using DomainStatus =
    eMarket.Domain.Catalog.Products.Nutrition.DietaryCompatibilityStatus;

namespace eMarket.Application.Nutrition.DietaryCompatibility;

public sealed class DietaryCompatibilityEvaluator
{
    public DietaryCompatibilityResult Evaluate(
        Product product,
        CustomerHealthProfile healthProfile)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(healthProfile);

        if (!healthProfile.HasActiveConsent)
        {
            return new DietaryCompatibilityResult(
                healthProfile.DietaryPreferences
                    .Select(preference =>
                        new DietaryPreferenceResult(
                            preference,
                            ApplicationStatus.ConsentRequired,
                            null))
                    .ToArray());
        }

        var results = healthProfile.DietaryPreferences
            .Select(preference => EvaluatePreference(product, preference))
            .ToArray();

        return new DietaryCompatibilityResult(results);
    }

    private static DietaryPreferenceResult EvaluatePreference(
        Product product,
        DietaryPreference preference)
    {
        var classificationType = preference switch
        {
            DietaryPreference.Vegetarian =>
                DietaryClassificationType.Vegetarian,

            DietaryPreference.Vegan =>
                DietaryClassificationType.Vegan,

            DietaryPreference.GlutenFree =>
                DietaryClassificationType.GlutenFree,

            DietaryPreference.LactoseFree =>
                DietaryClassificationType.LactoseFree,

            _ => (DietaryClassificationType?)null
        };

        if (preference is DietaryPreference.Vegan or DietaryPreference.Vegetarian)
        {
            var conflictingAllergens = preference == DietaryPreference.Vegan
                ? new[]
                {
                    AllergenType.Milk,
                    AllergenType.Eggs,
                    AllergenType.Fish,
                    AllergenType.Crustaceans,
                    AllergenType.Molluscs
                }
                : new[]
                {
                    AllergenType.Fish,
                    AllergenType.Crustaceans,
                    AllergenType.Molluscs
                };

            var conflicts = product.Allergens
                .Where(x => conflictingAllergens.Contains(x.Allergen))
                .ToArray();

            if (conflicts.Any(x => x.Presence == AllergenPresence.Contains))
            {
                return new DietaryPreferenceResult(
                    preference,
                    ApplicationStatus.NotCompatible,
                    "Product allergen information");
            }

            if (conflicts.Any(x => x.Presence == AllergenPresence.MayContain))
            {
                return Insufficient(preference);
            }

            if (product.AllergenInformationStatus is
                AllergenInformationStatus.Unknown or
                AllergenInformationStatus.Incomplete)
            {
                return Insufficient(preference);
            }
        }

        if (classificationType is null)
            return Insufficient(preference);

        var classification = product.DietaryClassifications
            .FirstOrDefault(x => x.Type == classificationType.Value);

        if (classification is null)
            return Insufficient(preference);

        if (preference == DietaryPreference.GlutenFree)
        {
            var glutenInformation = product.Allergens
                .Where(x => x.Allergen == AllergenType.CerealsContainingGluten)
                .ToArray();

            if (glutenInformation.Any(x =>
                    x.Presence == AllergenPresence.Contains ||
                    x.Presence == AllergenPresence.MayContain))
            {
                return new DietaryPreferenceResult(
                    preference,
                    ApplicationStatus.NotCompatible,
                    "Product allergen information");
            }

            if (product.AllergenInformationStatus is
                AllergenInformationStatus.Unknown or
                AllergenInformationStatus.Incomplete)
            {
                return Insufficient(preference);
            }
        }

        if (preference == DietaryPreference.LactoseFree &&
            product.AllergenInformationStatus is
                AllergenInformationStatus.Unknown or
                AllergenInformationStatus.Incomplete)
        {
            return Insufficient(preference);
        }

        var status = classification.Status switch
        {
            DomainStatus.Compatible => ApplicationStatus.Compatible,
            DomainStatus.NotCompatible => ApplicationStatus.NotCompatible,
            _ => ApplicationStatus.InsufficientInformation
        };

        return new DietaryPreferenceResult(
            preference,
            status,
            classification.Source);
    }

    private static DietaryPreferenceResult Insufficient(
        DietaryPreference preference)
    {
        return new DietaryPreferenceResult(
            preference,
            ApplicationStatus.InsufficientInformation,
            null);
    }
}

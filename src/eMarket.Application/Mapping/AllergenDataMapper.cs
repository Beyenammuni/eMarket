using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Mapping;

public static class AllergenDataMapper
{
    public static IReadOnlyCollection<ProductAllergen> Map(
        ProductId productId,
        NutritionDataResult data)
    {
        ArgumentNullException.ThrowIfNull(productId);
        ArgumentNullException.ThrowIfNull(data);

        var mapped = new Dictionary<AllergenType, (AllergenPresence Presence, string Tag)>();

        foreach (var tag in data.TracesTags)
        {
            if (TryMap(tag, out var allergen))
                mapped.TryAdd(allergen, (AllergenPresence.MayContain, tag));
        }

        foreach (var tag in data.AllergenTags)
        {
            if (TryMap(tag, out var allergen))
                mapped[allergen] = (AllergenPresence.Contains, tag);
        }

        return mapped.Select(item => ProductAllergen.Create(
            productId,
            item.Key,
            item.Value.Presence,
            data.SourceName,
            item.Value.Tag)).ToArray();
    }

    private static bool TryMap(string tag, out AllergenType allergen)
    {
        var normalized = tag.Trim().ToLowerInvariant();
        var separator = normalized.LastIndexOf(':');
        if (separator >= 0)
            normalized = normalized[(separator + 1)..];

        allergen = normalized switch
        {
            "gluten" or "cereals-containing-gluten" => AllergenType.CerealsContainingGluten,
            "crustaceans" => AllergenType.Crustaceans,
            "eggs" => AllergenType.Eggs,
            "fish" => AllergenType.Fish,
            "peanuts" => AllergenType.Peanuts,
            "soybeans" or "soy" => AllergenType.Soybeans,
            "milk" or "lactose" => AllergenType.Milk,
            "nuts" or "tree-nuts" => AllergenType.Nuts,
            "celery" => AllergenType.Celery,
            "mustard" => AllergenType.Mustard,
            "sesame" or "sesame-seeds" => AllergenType.Sesame,
            "sulphites" or "sulfites" or "sulphur-dioxide-and-sulphites" => AllergenType.Sulphites,
            "lupin" => AllergenType.Lupin,
            "molluscs" => AllergenType.Molluscs,
            _ => default
        };

        return normalized is
            "gluten" or "cereals-containing-gluten" or
            "crustaceans" or "eggs" or "fish" or "peanuts" or
            "soybeans" or "soy" or "milk" or "lactose" or
            "nuts" or "tree-nuts" or "celery" or "mustard" or
            "sesame" or "sesame-seeds" or "sulphites" or "sulfites" or
            "sulphur-dioxide-and-sulphites" or "lupin" or "molluscs";
    }
}

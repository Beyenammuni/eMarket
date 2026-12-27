using System.Text.Json;
using eMarket.Domain.Catalog.Products;

namespace eMarket.Application.Sales.Carts;

public sealed record SelectedProductOptionSnapshot(
    Guid GroupId,
    string GroupName,
    Guid OptionId,
    string OptionName,
    decimal AdditionalPrice);

public static class ProductOptionSelection
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool TryCreate(
        Product product,
        IReadOnlyCollection<Guid>? selectedOptionIds,
        out string json,
        out decimal additionalPrice)
    {
        var ids = selectedOptionIds ?? Array.Empty<Guid>();
        json = "[]";
        additionalPrice = 0m;

        if (ids.Any(x => x == Guid.Empty) || ids.Count != ids.Distinct().Count())
            return false;

        var activeGroups = product.OptionGroups.Where(x => x.IsActive).ToList();
        var allActiveOptions = activeGroups.SelectMany(x => x.Options.Where(o => o.IsActive)).ToList();
        var selected = allActiveOptions.Where(x => ids.Contains(x.Id)).ToList();

        if (selected.Count != ids.Count)
            return false;

        var snapshots = new List<SelectedProductOptionSnapshot>();
        foreach (var group in activeGroups)
        {
            var groupOptions = selected.Where(x => x.OptionGroupId == group.Id).ToList();
            var min = group.IsRequired ? Math.Max(1, group.MinSelections) : group.MinSelections;
            if (groupOptions.Count < min || groupOptions.Count > group.MaxSelections)
                return false;

            foreach (var option in groupOptions)
            {
                snapshots.Add(new SelectedProductOptionSnapshot(
                    group.Id, group.Name, option.Id, option.Name, option.AdditionalPrice));
                additionalPrice += option.AdditionalPrice;
            }
        }

        json = JsonSerializer.Serialize(
            snapshots.OrderBy(x => x.GroupId).ThenBy(x => x.OptionId),
            JsonOptions);
        return true;
    }

    public static IReadOnlyList<SelectedProductOptionSnapshot> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Array.Empty<SelectedProductOptionSnapshot>();

        var result = JsonSerializer.Deserialize<List<SelectedProductOptionSnapshot>>(json, JsonOptions);
        return result ?? new List<SelectedProductOptionSnapshot>();
    }

    public static decimal GetSnapshotAdditionalPrice(string? json)
    {
        return Read(json).Sum(x => x.AdditionalPrice);
    }

    public static bool AreStillValid(Product product, string? json, out decimal additionalPrice)
    {
        additionalPrice = 0m;
        var snapshots = Read(json);
        var ids = snapshots.Select(x => x.OptionId).ToArray();

        if (!TryCreate(product, ids, out var currentJson, out additionalPrice))
            return false;

        var current = Read(currentJson);
        return current.Count == snapshots.Count &&
            current.All(x => snapshots.Any(old =>
                old.OptionId == x.OptionId &&
                old.GroupId == x.GroupId &&
                old.GroupName == x.GroupName &&
                old.OptionName == x.OptionName &&
                old.AdditionalPrice == x.AdditionalPrice));
    }
}
using eMarket.Application.AI.Shopping.Models;

namespace eMarket.Application.Shopping.AdaptiveBasket;

public sealed class AdaptiveBasketOptimizer
{
    public IReadOnlyList<AdaptiveBasketPlan> Optimize(
        IReadOnlyList<ShoppingProductItem> candidates,
        decimal budget)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));

        var eligible = candidates
            .Where(x => x.Price > 0 && x.StockQuantity > 0)
            .GroupBy(x => x.ProductId)
            .Select(x => x.First())
            .ToList();

        return
        [
            BuildLowestCost(eligible, budget),
            BuildBalanced(eligible, budget),
            BuildFewestStores(eligible, budget)
        ];
    }

    private static AdaptiveBasketPlan BuildLowestCost(
        IReadOnlyList<ShoppingProductItem> candidates, decimal budget)
    {
        var selected = new Dictionary<Guid, int>();
        var remaining = budget;
        foreach (var item in candidates.OrderBy(x => x.Price).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            AddAffordableQuantity(item, selected, ref remaining);
        return CreatePlan(candidates, selected, budget, remaining,
            "lowest-cost", "الأكثر توفيراً",
            "أُعطيت الأولوية لأقل سعر للوحدة مع احترام المخزون والميزانية.");
    }

    private static AdaptiveBasketPlan BuildBalanced(
        IReadOnlyList<ShoppingProductItem> candidates, decimal budget)
    {
        var selected = new Dictionary<Guid, int>();
        var remaining = budget;
        // First pass: buy one unit from each affordable category, preferring
        // the least expensive available item in that category.
        foreach (var item in candidates
            .GroupBy(x => x.CategoryId)
            .Select(g => g.OrderBy(x => x.Price).First())
            .OrderBy(x => x.Price))
            AddAffordableQuantity(item, selected, ref remaining, maximumQuantity: 1);

        // Second pass: spend remaining budget using low-cost available units.
        foreach (var item in candidates.OrderBy(x => x.Price).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            AddAffordableQuantity(item, selected, ref remaining);

        return CreatePlan(candidates, selected, budget, remaining,
            "balanced", "السلة المتوازنة",
            "حاولت الخطة تغطية أكبر عدد من فئات المنتجات أولاً، ثم استخدمت المتبقي من الميزانية.");
    }

    private static AdaptiveBasketPlan BuildFewestStores(
        IReadOnlyList<ShoppingProductItem> candidates, decimal budget)
    {
        var selected = new Dictionary<Guid, int>();
        var remaining = budget;
        // Prefer the merchant with the broadest affordable in-stock assortment;
        // this is a deterministic heuristic, not a global mathematical optimum.
        var merchants = candidates
            .GroupBy(x => x.BusinessId)
            .OrderByDescending(g => g.Select(x => x.CategoryId).Distinct().Count())
            .ThenBy(g => g.Min(x => x.Price))
            .ThenBy(g => g.Key);

        foreach (var merchant in merchants)
        {
            foreach (var item in merchant.OrderBy(x => x.Price))
                AddAffordableQuantity(item, selected, ref remaining);
        }

        return CreatePlan(candidates, selected, budget, remaining,
            "fewest-stores", "متاجر أقل",
            "ترجّح الخطة المتاجر التي توفر تنوعاً أكبر من المنتجات المتاحة؛ وقد لا تكون أقل عدد ممكن عالمياً.");
    }

    private static void AddAffordableQuantity(
        ShoppingProductItem item,
        IDictionary<Guid, int> selected,
        ref decimal remaining,
        int? maximumQuantity = null)
    {
        if (item.Price <= 0 || item.StockQuantity <= 0 || remaining < item.Price)
            return;

        var alreadySelected = selected.GetValueOrDefault(item.ProductId);
        var available = Math.Max(0, item.StockQuantity - alreadySelected);
        var affordable = (int)decimal.Floor(remaining / item.Price);
        var quantity = Math.Min(available, affordable);
        if (maximumQuantity.HasValue)
            quantity = Math.Min(quantity, maximumQuantity.Value);
        if (quantity <= 0) return;

        selected[item.ProductId] = alreadySelected + quantity;
        remaining = decimal.Round(remaining - item.Price * quantity, 2);
    }

    private static AdaptiveBasketPlan CreatePlan(
        IReadOnlyList<ShoppingProductItem> candidates,
        IDictionary<Guid, int> selected,
        decimal budget,
        decimal remaining,
        string strategy,
        string title,
        string strategyExplanation)
    {
        var lines = candidates
            .Where(x => selected.ContainsKey(x.ProductId))
            .Select(x => new AdaptiveBasketLine(
                x.ProductId, x.BusinessId, x.Name, x.Price,
                selected[x.ProductId],
                decimal.Round(x.Price * selected[x.ProductId], 2),
                x.StockQuantity,
                strategyExplanation))
            .ToList();

        var total = decimal.Round(lines.Sum(x => x.LineTotal), 2);
        var explanations = new List<string>
        {
            strategyExplanation,
            "تم الاعتماد على بيانات الكتالوج والمخزون المتاحة وقت الحساب.",
            "هذه خطة إرشادية؛ يعاد التحقق من السعر والمخزون عند الإضافة إلى السلة والدفع."
        };
        if (lines.Count == 0)
            explanations.Add("لم تتوفر منتجات مؤهلة ضمن الميزانية والعملة المحددتين.");

        return new AdaptiveBasketPlan(
            strategy, title, total, decimal.Round(budget - total, 2),
            lines.Sum(x => x.Quantity), lines.Count,
            lines.Select(x => x.BusinessId).Distinct().Count(),
            lines, explanations);
    }
}

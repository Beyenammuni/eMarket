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

        // Canonical ordering makes the heuristic baseline reproducible even when
        // the repository returns equivalent rows in a different order.
        var eligible = candidates
            .Where(x => x.Price > 0 && x.StockQuantity > 0)
            .GroupBy(x => x.ProductId)
            .Select(x => x.OrderBy(p => p.Price)
                .ThenBy(p => p.BusinessId)
                .ThenBy(p => p.CategoryId)
                .First())
            .OrderBy(x => x.Price)
            .ThenBy(x => x.CategoryId)
            .ThenBy(x => x.BusinessId)
            .ThenBy(x => x.ProductId)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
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
        foreach (var item in candidates)
            AddAffordableQuantity(item, selected, ref remaining, maximumQuantity: 1);
        foreach (var item in candidates)
            AddAffordableQuantity(item, selected, ref remaining);
        return CreatePlan(candidates, selected, budget,
            "lowest-cost", "الأكثر توفيراً",
            "أُعطيت الأولوية لأقل سعر للوحدة مع احترام المخزون والميزانية.");
    }

    private static AdaptiveBasketPlan BuildBalanced(
        IReadOnlyList<ShoppingProductItem> candidates, decimal budget)
    {
        var selected = new Dictionary<Guid, int>();
        var remaining = budget;
        foreach (var item in candidates
            .GroupBy(x => x.CategoryId)
            .Select(g => g.OrderBy(x => x.Price)
                .ThenBy(x => x.BusinessId)
                .ThenBy(x => x.ProductId)
                .First())
            .OrderBy(x => x.CategoryId))
            AddAffordableQuantity(item, selected, ref remaining, maximumQuantity: 1);

        foreach (var item in candidates)
            AddAffordableQuantity(item, selected, ref remaining);

        return CreatePlan(candidates, selected, budget,
            "balanced", "السلة المتوازنة",
            "حاولت الخطة تغطية أكبر عدد من فئات المنتجات أولاً، ثم استخدمت المتبقي من الميزانية.");
    }

    private static AdaptiveBasketPlan BuildFewestStores(
        IReadOnlyList<ShoppingProductItem> candidates, decimal budget)
    {
        var selected = new Dictionary<Guid, int>();
        var remaining = budget;
        var merchants = candidates
            .GroupBy(x => x.BusinessId)
            .OrderByDescending(g => g.Select(x => x.CategoryId).Distinct().Count())
            .ThenBy(g => g.Min(x => x.Price))
            .ThenBy(g => g.Key);

        foreach (var merchant in merchants)
            foreach (var item in merchant
                .OrderBy(x => x.Price)
                .ThenBy(x => x.CategoryId)
                .ThenBy(x => x.ProductId))
                AddAffordableQuantity(item, selected, ref remaining);

        return CreatePlan(candidates, selected, budget,
            "fewest-stores", "متاجر أقل",
            "ترجّح الخطة المتاجر التي توفر تنوعاً أكبر من المنتجات المتاحة؛ وهي قاعدة تقريبية وليست حلاً أمثل عالمياً.");
    }

    private static void AddAffordableQuantity(
        ShoppingProductItem item,
        IDictionary<Guid, int> selected,
        ref decimal remaining,
        int? maximumQuantity = null)
    {
        if (item.Price <= 0 || item.StockQuantity <= 0 || remaining < item.Price)
            return;

        selected.TryGetValue(item.ProductId, out var alreadySelected);
        var available = Math.Max(0, item.StockQuantity - alreadySelected);
        var affordable = decimal.Floor(remaining / item.Price);
        var quantity = affordable >= available ? available : (int)affordable;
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

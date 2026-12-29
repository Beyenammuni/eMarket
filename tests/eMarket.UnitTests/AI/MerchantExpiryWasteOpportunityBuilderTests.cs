using eMarket.Application.AI.Merchant;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;

namespace eMarket.UnitTests.AI;

public sealed class MerchantExpiryWasteOpportunityBuilderTests
{
    [Fact]
    public void Build_allocates_expected_demand_by_FEFO_and_calculates_cost_safe_markdown_ceiling()
    {
        var productId = Guid.NewGuid();
        var earliestLotId = Guid.NewGuid();
        var laterLotId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var candidates = new[]
        {
            Candidate(earliestLotId, productId, "LOT-EARLY", asOfDate.AddDays(2), 2, 30, 25m, "TRY", true),
            Candidate(laterLotId, productId, "LOT-LATE", asOfDate.AddDays(5), 10, 30, 25m, "TRY", true)
        };

        var result = MerchantExpiryWasteOpportunityBuilder.Build(
            candidates, asOfDate, maximumExpiryHorizonDays: 30, minimumMarginPercent: 10m);

        var opportunity = Assert.Single(result);
        Assert.Equal(laterLotId, opportunity.LotId);
        Assert.Equal(6, opportunity.AtRiskUnits);
        Assert.Equal(6m, opportunity.ExpectedDemandBeforeExpiry);
        Assert.Equal(27.78m, opportunity.MinimumSellingPrice);
        Assert.Equal(20.63m, opportunity.MaximumSafeDiscountPercent);
        Assert.Equal(150m, opportunity.AtRiskCostExposure);
        Assert.True(opportunity.MarkdownEligible);
        Assert.Equal("AtRisk", opportunity.Status);
    }


    [Fact]
    public void Build_does_not_count_expired_early_lot_units_as_demand_cover_for_later_lots()
    {
        var productId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var earlyLotId = Guid.NewGuid();
        var laterLotId = Guid.NewGuid();
        var candidates = new[]
        {
            Candidate(earlyLotId, productId, "LOT-EARLY-LARGE", asOfDate.AddDays(2), 10, 30, 20m, "TRY", true),
            Candidate(laterLotId, productId, "LOT-LATER", asOfDate.AddDays(10), 10, 30, 20m, "TRY", true)
        };

        var result = MerchantExpiryWasteOpportunityBuilder.Build(candidates, asOfDate);

        var early = Assert.Single(result, item => item.LotId == earlyLotId);
        var later = Assert.Single(result, item => item.LotId == laterLotId);
        Assert.Equal(7, early.AtRiskUnits);
        Assert.Equal(2, later.AtRiskUnits);
    }

    [Fact]
    public void Build_does_not_recommend_markdown_without_matching_lot_cost()
    {
        var productId = Guid.NewGuid();
        var candidate = Candidate(
            Guid.NewGuid(), productId, "LOT-NOCOST",
            new DateOnly(2026, 12, 25), 5, 1, null, null, true);

        var result = MerchantExpiryWasteOpportunityBuilder.Build(
            [candidate], new DateOnly(2026, 12, 24));

        var opportunity = Assert.Single(result);
        Assert.Equal(5, opportunity.AtRiskUnits);
        Assert.False(opportunity.MarkdownEligible);
        Assert.Null(opportunity.MaximumSafeDiscountPercent);
        Assert.Contains("unit cost is missing", opportunity.MarkdownReason);
    }

    [Fact]
    public void Build_abstains_from_expiry_risk_and_markdown_when_no_recent_sales_are_observed()
    {
        var asOfDate = new DateOnly(2026, 12, 24);
        var candidate = Candidate(
            Guid.NewGuid(), Guid.NewGuid(), "LOT-NO-SALES",
            asOfDate.AddDays(2), 5, 0, 20m, "TRY", true);

        var opportunity = Assert.Single(MerchantExpiryWasteOpportunityBuilder.Build(
            [candidate], asOfDate));

        Assert.Equal("DemandHistoryInsufficient", opportunity.Status);
        Assert.Equal(0, opportunity.AtRiskUnits);
        Assert.Null(opportunity.ExpectedDemandBeforeExpiry);
        Assert.Null(opportunity.AtRiskCostExposure);
        Assert.False(opportunity.MarkdownEligible);
        Assert.Null(opportunity.MaximumSafeDiscountPercent);
        Assert.Contains("complete 30-day demand window is unavailable", opportunity.MarkdownReason);
    }

    [Fact]
    public void Build_keeps_sales_and_fefo_exposure_independent_per_variant()
    {
        var productId = Guid.NewGuid();
        var fastVariantId = Guid.NewGuid();
        var zeroDemandVariantId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var candidates = new[]
        {
            Candidate(Guid.NewGuid(), productId, "FAST-VARIANT-LOT",
                asOfDate.AddDays(4), 10, 30, 5m, "TRY", true) with
            {
                VariantId = fastVariantId,
                HasCompleteSalesWindow = true,
                CurrentUnitPrice = 10m
            },
            Candidate(Guid.NewGuid(), productId, "ZERO-VARIANT-LOT",
                asOfDate.AddDays(4), 10, 0, 5m, "TRY", true) with
            {
                VariantId = zeroDemandVariantId,
                HasCompleteSalesWindow = true,
                CurrentUnitPrice = 10m
            }
        };

        var result = MerchantExpiryWasteOpportunityBuilder.Build(
            candidates, asOfDate, maximumExpiryHorizonDays: 30, minimumMarginPercent: 20m);

        var fast = Assert.Single(result, x => x.VariantId == fastVariantId);
        var zero = Assert.Single(result, x => x.VariantId == zeroDemandVariantId);
        Assert.Equal(1m, fast.DailySalesRate);
        Assert.Equal(5, fast.AtRiskUnits);
        Assert.Equal(6.25m, fast.MinimumSellingPrice);
        Assert.Equal(37.5m, fast.MaximumSafeDiscountPercent);
        Assert.True(fast.MarkdownEligible);
        Assert.Equal("ZeroObservedDemand", zero.Status);
        Assert.Equal(0, zero.AtRiskUnits);
        Assert.False(zero.MarkdownEligible);
    }

    [Fact]
    public void Build_blocks_inactive_variant_lots_from_markdown()
    {
        var candidate = Candidate(
            Guid.NewGuid(), Guid.NewGuid(), "INACTIVE-VARIANT",
            new DateOnly(2026, 12, 26), 5, 30, 5m, "TRY", true) with
        {
            VariantId = Guid.NewGuid(),
            IsVariantActive = false,
            HasCompleteSalesWindow = true
        };

        var opportunity = Assert.Single(MerchantExpiryWasteOpportunityBuilder.Build(
            [candidate], new DateOnly(2026, 12, 24)));

        Assert.Equal("VariantInactive", opportunity.Status);
        Assert.False(opportunity.MarkdownEligible);
        Assert.Null(opportunity.MaximumSafeDiscountPercent);
        Assert.Contains("variant is inactive", opportunity.MarkdownReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_rejects_duplicate_lot_identifiers()
    {
        var lotId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var candidate = Candidate(
            lotId, productId, "LOT-DUPLICATE",
            asOfDate.AddDays(2), 3, 10, 20m, "TRY", true);

        var exception = Assert.Throws<ArgumentException>(() =>
            MerchantExpiryWasteOpportunityBuilder.Build([candidate, candidate], asOfDate));

        Assert.Contains("Lot identifiers must be unique", exception.Message);
    }

    [Fact]
    public void Build_rejects_inconsistent_product_sales_totals_across_lot_candidates()
    {
        var productId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var candidates = new[]
        {
            Candidate(Guid.NewGuid(), productId, "LOT-A", asOfDate.AddDays(2), 3, 10, 20m, "TRY", true),
            Candidate(Guid.NewGuid(), productId, "LOT-B", asOfDate.AddDays(4), 4, 12, 20m, "TRY", true)
        };

        var exception = Assert.Throws<ArgumentException>(() =>
            MerchantExpiryWasteOpportunityBuilder.Build(candidates, asOfDate));

        Assert.Contains("must be consistent", exception.Message);
    }

    [Fact]
    public void Build_never_suggests_markdown_for_expired_or_unverified_lots()
    {
        var productId = Guid.NewGuid();
        var asOfDate = new DateOnly(2026, 12, 24);
        var expired = Candidate(Guid.NewGuid(), productId, "LOT-EXPIRED",
            asOfDate.AddDays(-1), 3, 0, 20m, "TRY", true);
        var unverified = Candidate(Guid.NewGuid(), productId, "LOT-UNVERIFIED",
            asOfDate.AddDays(1), 4, 0, 20m, "TRY", false);

        var result = MerchantExpiryWasteOpportunityBuilder.Build(
            [expired, unverified], asOfDate);

        Assert.Equal(2, result.Count);
        var expiredOpportunity = Assert.Single(result, item => item.Status == "Expired");
        Assert.False(expiredOpportunity.MarkdownEligible);
        Assert.Equal(60m, expiredOpportunity.AtRiskCostExposure);
        var unverifiedOpportunity = Assert.Single(result, item => item.Status == "StorageReviewRequired");
        Assert.False(unverifiedOpportunity.MarkdownEligible);
        Assert.Equal(80m, unverifiedOpportunity.AtRiskCostExposure);
    }


    [Fact]
    public void Build_preserves_cost_exposure_but_blocks_markdown_when_currencies_differ()
    {
        var candidate = Candidate(
            Guid.NewGuid(), Guid.NewGuid(), "LOT-FX",
            new DateOnly(2026, 12, 25), 5, 1, 25m, "USD", true);

        var result = MerchantExpiryWasteOpportunityBuilder.Build(
            [candidate], new DateOnly(2026, 12, 24));

        var opportunity = Assert.Single(result);
        Assert.Equal(125m, opportunity.AtRiskCostExposure);
        Assert.False(opportunity.MarkdownEligible);
        Assert.Null(opportunity.MinimumSellingPrice);
        Assert.Contains("currency does not match", opportunity.MarkdownReason);
    }

    [Fact]
    public void Build_uses_remaining_lot_quantity_after_write_off()
    {
        var now = new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc);
        var asOfDate = DateOnly.FromDateTime(now);
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var lot = InventoryLot.Receive(
            branchId, productId, null, "LOT-AFTER-WRITEOFF",
            now, asOfDate.AddDays(2), 10, "Ambient", 20m, "TRY");
        lot.VerifyStorage("Verified before write-off", now.AddMinutes(1));
        lot.RemoveAvailableQuantity(4, now.AddMinutes(2));

        var candidate = new MerchantExpiryLotCandidate(
            lot.Id,
            productId.Value,
            "Milk 1L",
            lot.LotCode,
            lot.ReceivedAtUtc,
            lot.ExpiryDate,
            lot.AvailableQuantity,
            lot.IsBlocked,
            lot.StorageVerifiedAtUtc.HasValue,
            lot.UnitCost,
            lot.CostCurrency,
            35m,
            "TRY",
            UnitsLast30Days: 30);

        var opportunity = Assert.Single(MerchantExpiryWasteOpportunityBuilder.Build(
            [candidate], asOfDate));

        Assert.Equal(6, opportunity.AvailableUnits);
        Assert.Equal(3, opportunity.AtRiskUnits);
        Assert.Equal(60m, opportunity.AtRiskCostExposure);
    }

    private static MerchantExpiryLotCandidate Candidate(
        Guid lotId,
        Guid productId,
        string lotCode,
        DateOnly expiryDate,
        int availableUnits,
        int unitsLast30Days,
        decimal? unitCost,
        string? costCurrency,
        bool storageVerified)
        => new(
            lotId,
            productId,
            "Milk 1L",
            lotCode,
            new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc),
            expiryDate,
            availableUnits,
            IsBlocked: false,
            StorageVerified: storageVerified,
            UnitCost: unitCost,
            CostCurrency: costCurrency,
            CurrentUnitPrice: 35m,
            CurrentCurrency: "TRY",
            UnitsLast30Days: unitsLast30Days);
}

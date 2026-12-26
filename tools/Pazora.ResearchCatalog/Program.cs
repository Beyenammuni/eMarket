using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pazora.ResearchCatalog.Services;
using Pazora.ResearchCatalog.Storage;
using Pazora.ResearchCatalog.Models;

var store = new JsonResearchDataStore();

try
{
    if (args.Length == 3 && args[0].Equals("import", StringComparison.OrdinalIgnoreCase))
    {
        var import = await store.LoadImportAsync(args[1]);
        var snapshot = new CatalogImportService().Import(import);
        var path = await store.SaveSnapshotAsync(snapshot, args[2]);

        Console.WriteLine($"Imported {snapshot.ProductCount} public catalog products.");
        Console.WriteLine($"Snapshot: {snapshot.SnapshotId}");
        Console.WriteLine($"SHA-256: {snapshot.ContentSha256}");
        Console.WriteLine($"Saved outside the store database: {path}");
        return 0;
    }

    if (args.Length == 7 && args[0].Equals("generate-sales", StringComparison.OrdinalIgnoreCase))
    {
        var snapshot = await store.LoadSnapshotAsync(args[1]);
        if (!DateOnly.TryParseExact(args[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
            !DateOnly.TryParseExact(args[4], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate) ||
            !int.TryParse(args[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
        {
            Console.Error.WriteLine("Dates must use yyyy-MM-dd and seed must be an integer.");
            return 2;
        }

        if (!args[6].Equals("--confirm-synthetic-only", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Pass --confirm-synthetic-only to make the simulated nature explicit.");
            return 2;
        }

        var dataset = new SyntheticSalesGenerator().Generate(snapshot, fromDate, toDate, seed);
        var path = await store.SaveSyntheticSalesAsync(dataset, args[2]);

        Console.WriteLine($"Generated {dataset.Records.Count} synthetic daily records.");
        Console.WriteLine("WARNING: This is simulated test data, not actual retailer sales.");
        Console.WriteLine($"Saved separately: {path}");
        return 0;
    }

    if ((args.Length == 7 || args.Length == 8) && args[0].Equals("generate-simulation-v2", StringComparison.OrdinalIgnoreCase))
    {
        var snapshot = await store.LoadSnapshotAsync(args[1]);
        if (!DateOnly.TryParseExact(args[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
            !DateOnly.TryParseExact(args[4], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate) ||
            !int.TryParse(args[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
        {
            Console.Error.WriteLine("Dates must use yyyy-MM-dd and seed must be an integer.");
            return 2;
        }

        if (!args[6].Equals("--confirm-synthetic-only", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Pass --confirm-synthetic-only to make the simulated nature explicit.");
            return 2;
        }

        var options = args.Length == 8
            ? await store.LoadSyntheticDemandSimulationOptionsAsync(args[7])
            : null;
        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, fromDate, toDate, seed, options);
        var path = await store.SaveSyntheticDemandSimulationV2Async(dataset, args[2]);

        Console.WriteLine($"Generated {dataset.Records.Count} synthetic v2 demand/inventory records.");
        Console.WriteLine("WARNING: Demand, inventory, replenishment, promotions and sales are simulated assumptions.");
        Console.WriteLine($"Dataset: {dataset.DatasetId}");
        Console.WriteLine($"Saved separately: {path}");
        return 0;
    }

    if (args.Length == 8 && args[0].Equals("generate-dairy-simulation", StringComparison.OrdinalIgnoreCase))
    {
        var snapshot = await store.LoadSnapshotAsync(args[1]);

        if (!DateOnly.TryParseExact(args[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate) ||
            !DateOnly.TryParseExact(args[4], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate) ||
            !int.TryParse(args[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
        {
            Console.Error.WriteLine("Dates must use yyyy-MM-dd and seed must be an integer.");
            return 2;
        }

        if (!args[6].Equals("--confirm-synthetic-only", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Pass --confirm-synthetic-only to confirm synthetic data generation.");
            return 2;
        }

        var profiles = await store.LoadDairyProfilesAsync(args[7]);

        var options = new DairyRetailSimulationOptions
        {
            RandomSeed = seed,
            FromDate = fromDate,
            ToDate = toDate,
            SupplierArrivalDelayDays = 0,
            AnnualTrendRate = 0.05,
            AnnualSeasonalityAmplitude = 0.10
        };

        var dataset = new DairyRetailSimulationGeneratorV1()
            .Generate(snapshot, profiles, options);

        var path = await store.SaveDairySimulationV1Async(dataset, args[2]);

        Console.WriteLine($"Generated {dataset.DailyRecords.Count} synthetic dairy daily records.");
        Console.WriteLine($"Products: {dataset.Products.Count}");
        Console.WriteLine($"Purchase orders: {dataset.PurchaseOrders.Count}");
        Console.WriteLine($"Lots: {dataset.Lots.Count}");
        Console.WriteLine("WARNING: Demand, inventory, shelf life and supplier parameters are research assumptions.");
        Console.WriteLine($"Saved separately: {path}");
        return 0;
    }

    if (args.Length == 3 && args[0].Equals("evaluate-stockout-censoring-v2", StringComparison.OrdinalIgnoreCase))
    {
        var dataset = await store.LoadSyntheticDemandSimulationV2Async(args[1]);
        var result = new SyntheticStockoutCensoringEvaluator().Evaluate(dataset);
        var path = await store.SaveSyntheticStockoutCensoringReportAsync(result, args[2]);

        Console.WriteLine("WARNING: SYNTHETIC CENSORING EXPERIMENT ONLY. Not retailer observations.");
        Console.WriteLine($"Latent demand: {result.LatentDemandUnits}; realized sales: {result.RealizedSalesUnits}; lost sales: {result.LostSalesUnits}");
        Console.WriteLine($"Censored product-days: {result.CensoredProductDays}/{result.ProductDays} ({result.CensoredProductDayPercent?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}%)");
        Console.WriteLine($"Observed-sales forecast WAPE against latent demand: {result.ObservedSalesForecastWapeAgainstLatentDemandPercent?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}%");
        Console.WriteLine($"Latent-demand oracle WAPE: {result.LatentDemandOracleForecastWapePercent?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}%");
        Console.WriteLine($"Saved censoring report: {path}");
        return 0;
    }

    if (args.Length == 4 && args[0].Equals("replay-simulation-v2", StringComparison.OrdinalIgnoreCase))
    {
        var dataset = await store.LoadSyntheticDemandSimulationV2Async(args[1]);
        var options = await store.LoadSyntheticReplenishmentReplayOptionsAsync(args[2]);
        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);
        var path = await store.SaveSyntheticReplenishmentReplayResultAsync(result, args[3]);

        Console.WriteLine("WARNING: SYNTHETIC SCENARIO ONLY. This is not retailer performance evidence.");
        Console.WriteLine($"Fill rate: {result.FillRatePercent?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}%");
        Console.WriteLine($"Lost sales: {result.LostSalesUnits}; stockout days: {result.StockoutDays}");
        Console.WriteLine($"Supplier capacity shortfall: {result.SupplierCapacityShortfallUnits}");
        Console.WriteLine($"Holding cost: {result.HoldingCost}");
        Console.WriteLine($"Saved replay report: {path}");
        return 0;
    }

    if (args.Length == 4 && args[0].Equals("compare-replenishment-v2", StringComparison.OrdinalIgnoreCase))
    {
        var dataset = await store.LoadSyntheticDemandSimulationV2Async(args[1]);
        var scenarioSet = await store.LoadSyntheticReplenishmentScenarioSetAsync(args[2]);
        var result = new SyntheticReplenishmentScenarioRunner().Evaluate(dataset, scenarioSet);
        var path = await store.SaveSyntheticReplenishmentScenarioComparisonAsync(result, args[3]);

        Console.WriteLine("WARNING: SYNTHETIC SCENARIO COMPARISON ONLY. Not retailer performance evidence.");
        foreach (var scenario in result.Scenarios)
        {
            var metrics = scenario.Result;
            Console.WriteLine($"{scenario.Name}: fill rate={metrics.FillRatePercent?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}%; " +
                $"lost={metrics.LostSalesUnits}; stockout days={metrics.StockoutDays}; " +
                $"orders={metrics.OrdersPlaced}; units={metrics.UnitsOrdered}; " +
                $"capacity shortfall={metrics.SupplierCapacityShortfallUnits}; holding cost={metrics.HoldingCost}");
        }
        Console.WriteLine($"Saved scenario comparison: {path}");
        return 0;
    }

    PrintUsage();
    return 2;
}
catch (Exception exception) when (exception is not OperationCanceledException)
{
    Console.Error.WriteLine($"Research catalog operation failed: {exception.Message}");
    return 1;
}

static void PrintUsage()
{
    Console.WriteLine("Pazora Research Catalog (file-based; does not connect to AppDbContext).");
    Console.WriteLine("Import:         dotnet run --project tools/Pazora.ResearchCatalog -- import <input.json> <research-data-directory>");
    Console.WriteLine("Generate sales v1: dotnet run --project tools/Pazora.ResearchCatalog -- generate-sales <snapshot.json> <research-data-directory> <yyyy-MM-dd> <yyyy-MM-dd> <seed> --confirm-synthetic-only");
    Console.WriteLine("Generate dairy simulation: dotnet run --project tools/Pazora.ResearchCatalog -- generate-dairy-simulation <snapshot.json> <research-data-directory> <yyyy-MM-dd> <yyyy-MM-dd> <seed> --confirm-synthetic-only <profiles.json>");
    Console.WriteLine("Evaluate stockout censoring: dotnet run --project tools.Pazora.ResearchCatalog -- evaluate-stockout-censoring-v2 <synthetic-v2-dataset.json> <report.json>");
    Console.WriteLine("Generate simulation v2: dotnet run --project tools/Pazora.ResearchCatalog -- generate-simulation-v2 <snapshot.json> <research-data-directory> <yyyy-MM-dd> <yyyy-MM-dd> <seed> --confirm-synthetic-only [options.json]");
}

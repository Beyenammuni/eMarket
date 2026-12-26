using System.Text.Json;
using System.Text.Json.Serialization;
using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace Pazora.ResearchCatalog.Storage;

public sealed class JsonResearchDataStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public async Task<string> SaveSnapshotAsync(
        PublicCatalogSnapshot snapshot,
        string researchDataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var directory = Path.Combine(Path.GetFullPath(researchDataDirectory), "public-catalog-snapshots");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{snapshot.SnapshotId}.json");
        await WriteNewFileAsync(path, snapshot, cancellationToken);
        return path;
    }

    public async Task<string> SaveSyntheticSalesAsync(
        SyntheticDailySalesDataset dataset,
        string researchDataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);

        if (!dataset.IsSynthetic || dataset.DatasetType != "SyntheticDailySales")
            throw new InvalidDataException("Only explicitly synthetic daily sales datasets can be stored here.");

        if (!Guid.TryParseExact(dataset.DatasetId, "N", out _))
            throw new InvalidDataException("Synthetic dataset ID must be a GUID in N format.");

        var directory = Path.Combine(Path.GetFullPath(researchDataDirectory), "synthetic-daily-sales");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{dataset.DatasetId}.json");
        await WriteNewFileAsync(path, dataset, cancellationToken);
        return path;
    }

    public async Task<string> SaveSyntheticDemandSimulationV2Async(
        SyntheticDemandSimulationDatasetV2 dataset,
        string researchDataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);

        if (!dataset.IsSynthetic || dataset.DatasetType != "SyntheticDemandInventorySimulation" ||
            dataset.SchemaVersion != 2)
            throw new InvalidDataException("Only explicitly synthetic v2 demand simulation datasets can be stored here.");

        if (!Guid.TryParseExact(dataset.DatasetId, "N", out _))
            throw new InvalidDataException("Synthetic dataset ID must be a GUID in N format.");

        var directory = Path.Combine(Path.GetFullPath(researchDataDirectory), "synthetic-demand-simulations-v2");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{dataset.DatasetId}.json");
        await WriteNewFileAsync(path, dataset, cancellationToken);
        return path;
    }

    public async Task<string> SaveDairySimulationV1Async(
        DairyRetailSimulationDatasetV1 dataset,
        string researchDataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);

        if (!dataset.IsSynthetic ||
            dataset.DatasetType != "DairyRetailSimulation" ||
            dataset.SchemaVersion != 1)
            throw new InvalidDataException("Only explicitly synthetic dairy simulation v1 datasets can be stored here.");

        if (!Guid.TryParseExact(dataset.DatasetId, "N", out _))
            throw new InvalidDataException("Dataset ID must be a GUID in N format.");

        var directory = Path.Combine(
            Path.GetFullPath(researchDataDirectory),
            "dairy-retail-simulations");

        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, $"{dataset.DatasetId}.json");
        await WriteNewFileAsync(path, dataset, cancellationToken);
        return path;
    }

    public async Task<IReadOnlyList<DairyProductProfile>> LoadDairyProfilesAsync(
        string profilesPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(profilesPath);
        return await JsonSerializer.DeserializeAsync<List<DairyProductProfile>>(
                   stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException("Dairy profiles JSON is empty.");
    }
    public async Task<SyntheticDemandSimulationOptions> LoadSyntheticDemandSimulationOptionsAsync(
        string optionsPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(optionsPath);
        return await JsonSerializer.DeserializeAsync<SyntheticDemandSimulationOptions>(
                   stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException("Simulation options JSON did not contain options.");
    public async Task<SyntheticDemandSimulationOptions> LoadSyntheticDemandSimulationOptionsAsync(
        string optionsPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(optionsPath);
        return await JsonSerializer.DeserializeAsync<SyntheticDemandSimulationOptions>(
                   stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException("Simulation options JSON did not contain options.");
    }


    public async Task<SyntheticDemandSimulationDatasetV2> LoadSyntheticDemandSimulationV2Async(
        string datasetPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(datasetPath);
        var dataset = await JsonSerializer.DeserializeAsync<SyntheticDemandSimulationDatasetV2>(
            stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Synthetic simulation JSON did not contain a dataset.");
        if (!dataset.IsSynthetic || dataset.DatasetType != "SyntheticDemandInventorySimulation" ||
            dataset.SchemaVersion != 2)
            throw new InvalidDataException("Only explicitly synthetic demand simulation v2 datasets can be replayed.");
        return dataset;
    }

    public async Task<SyntheticReplenishmentReplayOptions> LoadSyntheticReplenishmentReplayOptionsAsync(
        string optionsPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(optionsPath);
        return await JsonSerializer.DeserializeAsync<SyntheticReplenishmentReplayOptions>(
            stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Replay options JSON did not contain options.");
    }

    public async Task<SyntheticReplenishmentScenarioSet> LoadSyntheticReplenishmentScenarioSetAsync(
        string scenarioSetPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(scenarioSetPath);
        return await JsonSerializer.DeserializeAsync<SyntheticReplenishmentScenarioSet>(
            stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Scenario set JSON did not contain a scenario set.");
    }

    public async Task<string> SaveSyntheticReplenishmentReplayResultAsync(
        SyntheticReplenishmentReplayResult result,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.IsSynthetic || !result.Warning.Contains("SYNTHETIC SCENARIO ONLY", StringComparison.Ordinal))
            throw new InvalidDataException("Only explicitly synthetic replay results can be stored here.");

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Output path must include a directory.");
        Directory.CreateDirectory(directory);
        await WriteNewFileAsync(fullPath, result, cancellationToken);
        return fullPath;
    }

    public async Task<string> SaveSyntheticReplenishmentScenarioComparisonAsync(
        SyntheticReplenishmentScenarioComparisonResult result,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.IsSynthetic ||
            !result.Warning.Contains("SYNTHETIC SCENARIO COMPARISON ONLY", StringComparison.Ordinal))
            throw new InvalidDataException("Only explicitly synthetic scenario comparisons can be stored here.");

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Output path must include a directory.");
        Directory.CreateDirectory(directory);
        await WriteNewFileAsync(fullPath, result, cancellationToken);
        return fullPath;
    }

    public async Task<string> SaveSyntheticStockoutCensoringReportAsync(
        SyntheticStockoutCensoringReport report,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (!report.IsSynthetic ||
            !report.Warning.Contains("SYNTHETIC CENSORING EXPERIMENT ONLY", StringComparison.Ordinal))
            throw new InvalidDataException("Only explicitly synthetic stockout-censoring reports can be stored here.");

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Output path must include a directory.");
        Directory.CreateDirectory(directory);
        await WriteNewFileAsync(fullPath, report, cancellationToken);
        return fullPath;
    }

    public async Task<PublicCatalogSnapshot> LoadSnapshotAsync(
        string snapshotPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(snapshotPath);
        return await JsonSerializer.DeserializeAsync<PublicCatalogSnapshot>(
                   stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException("Snapshot JSON did not contain a catalog snapshot.");
    }

    public async Task<ExternalCatalogImport> LoadImportAsync(
        string importPath,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(importPath);
        return await JsonSerializer.DeserializeAsync<ExternalCatalogImport>(
                   stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException("Import JSON did not contain a catalog import.");
    }

    private static async Task WriteNewFileAsync<T>(
        string path,
        T value,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        await JsonSerializer.SerializeAsync(stream, value, JsonOptions, cancellationToken);
    }
}

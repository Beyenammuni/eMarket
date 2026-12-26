namespace Pazora.ResearchCatalog.Services;

public sealed record SyntheticReplenishmentScenarioSet
{
    public required string Name { get; init; }
    public required IReadOnlyList<SyntheticReplenishmentScenario> Scenarios { get; init; }
}

public sealed record SyntheticReplenishmentScenario
{
    public required string Name { get; init; }
    public required SyntheticReplenishmentReplayOptions Options { get; init; }
}

public sealed record SyntheticReplenishmentScenarioComparisonResult(
    bool IsSynthetic,
    string Warning,
    string DatasetId,
    string ScenarioSetName,
    IReadOnlyList<SyntheticReplenishmentScenarioResult> Scenarios);

public sealed record SyntheticReplenishmentScenarioResult(
    string Name,
    SyntheticReplenishmentReplayResult Result);

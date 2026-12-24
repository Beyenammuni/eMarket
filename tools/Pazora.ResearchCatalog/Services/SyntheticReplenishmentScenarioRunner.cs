using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

public sealed class SyntheticReplenishmentScenarioRunner
{
    public SyntheticReplenishmentScenarioComparisonResult Evaluate(
        SyntheticDemandSimulationDatasetV2 dataset,
        SyntheticReplenishmentScenarioSet scenarioSet)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(scenarioSet);

        if (string.IsNullOrWhiteSpace(scenarioSet.Name))
            throw new ArgumentException("Scenario set name is required.", nameof(scenarioSet));
        if (scenarioSet.Scenarios is null || scenarioSet.Scenarios.Count < 2 ||
            scenarioSet.Scenarios.Count > 100)
            throw new ArgumentException("A comparison requires between 2 and 100 scenarios.", nameof(scenarioSet));
        if (scenarioSet.Scenarios.Any(scenario =>
                scenario is null || string.IsNullOrWhiteSpace(scenario.Name) || scenario.Options is null))
            throw new ArgumentException("Every scenario requires a name and options.", nameof(scenarioSet));
        if (scenarioSet.Scenarios.Select(scenario => scenario.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != scenarioSet.Scenarios.Count)
            throw new ArgumentException("Scenario names must be unique.", nameof(scenarioSet));

        var replay = new SyntheticReplenishmentPolicyReplay();
        var results = scenarioSet.Scenarios
            .Select(scenario => new SyntheticReplenishmentScenarioResult(
                scenario.Name,
                replay.Evaluate(dataset, scenario.Options)))
            .ToArray();

        return new SyntheticReplenishmentScenarioComparisonResult(
            true,
            "SYNTHETIC SCENARIO COMPARISON ONLY. All demand and policy outcomes are simulated; this is not retailer performance evidence.",
            dataset.DatasetId,
            scenarioSet.Name,
            results);
    }
}

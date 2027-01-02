using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Writes a failure down, as it was or as small as it gets.
/// </summary>
internal static class FailureWriter
{
    /// <summary>
    /// Writes a failure down.
    /// </summary>
    /// <param name="site">The site to run on.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="result">What came of it.</param>
    /// <param name="broken">The rule it breaks.</param>
    /// <param name="folder">The folder for the file.</param>
    /// <param name="shrinks">Whether to make it smaller first.</param>
    /// <param name="cancellationToken">A token that stops it.</param>
    /// <returns>The path of the file.</returns>
    public static async Task<string> WriteAsync(
        SimulatedSite site,
        CallScenario scenario,
        ScenarioResult result,
        BrokenRule broken,
        string folder,
        bool shrinks,
        CancellationToken cancellationToken)
    {
        var original = scenario with { Faults = result.Faults ?? scenario.Faults };
        var smallest = new ShrunkScenario<CallScenario>(original, result, 0);

        if (shrinks)
        {
            var shrinker = new ScenarioShrinker<CallScenario>(CallScenarioCheck.CreateRunner(site, ruleId: broken.RuleId), new CallScenarioSimplifier());
            smallest = await shrinker.ShrinkAsync(original, result, broken.RuleId, cancellationToken);
        }

        var last = smallest.Result.BrokenRules.First(rule => rule.RuleId == broken.RuleId);
        var name = string.Concat(broken.RuleId.Select(letter => char.IsLetterOrDigit(letter) ? letter : '-'));
        var path = Path.Combine(folder, $"{name}-{smallest.Result.Trace.GetHash()[..12]}.json");

        await new FailureFile<CallScenario>
        {
            ScenarioType = CallScenarioCheck.Name,
            ScenarioVersion = CallScenarioCheck.Version,
            Commit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            Seed = scenario.Seed,
            RuleId = broken.RuleId,
            Message = last.Message,
            State = last.State,
            Scenario = smallest.Scenario,
            Original = original,
            Trace = smallest.Result.Trace.Entries,
            Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["Database"] = "SQLite" },
        }.WriteAsync(path, cancellationToken);

        return path;
    }
}

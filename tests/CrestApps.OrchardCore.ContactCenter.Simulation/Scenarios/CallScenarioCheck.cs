using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// How a call scenario is run, and what its failure files say they hold.
/// </summary>
public static class CallScenarioCheck
{
    /// <summary>
    /// What a failure file says it holds.
    /// </summary>
    public const string Name = "call-simulation";

    /// <summary>
    /// The version of <see cref="CallScenario"/>: one more whenever an older file would mean something else.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// Creates what runs a scenario.
    /// </summary>
    /// <param name="site">The site to run on.</param>
    /// <param name="onRun">Called after each run.</param>
    /// <param name="ruleId">The rule whose breaking ends a run. Any rule does when nothing is given.</param>
    /// <returns>The runner.</returns>
    public static ScenarioRunner<CallScenario> CreateRunner(SimulatedSite site, Action<CallWorld> onRun = null, string ruleId = null)
        => new(Name, Version, async (scenario, cancellationToken) =>
        {
            var world = await CallWorld.RunAsync(site, scenario, run => run.StopsAt = broken => ruleId is null || broken.RuleId == ruleId, cancellationToken);
            onRun?.Invoke(world);

            return world.GetResult();
        });
}

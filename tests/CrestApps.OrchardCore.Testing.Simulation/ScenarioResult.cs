namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// How a run of a scenario ended.
/// </summary>
/// <param name="Trace">What happened.</param>
/// <param name="BrokenRules">The rules that didn't hold, in the order they were found.</param>
public sealed record ScenarioResult(SimulationTrace Trace, IReadOnlyList<BrokenRule> BrokenRules)
{
    /// <summary>
    /// Gets the faults that happened, when the run drew them, or <see langword="null"/>.
    /// </summary>
    public FaultPlan Faults { get; init; }

    /// <summary>
    /// Gets the choices of the scheduler, when the run had one, or <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<ScheduleStep> Schedule { get; init; }

    /// <summary>
    /// Says whether a rule was broken.
    /// </summary>
    /// <param name="ruleId">The rule.</param>
    public bool Breaks(string ruleId)
        => BrokenRules.Any(rule => rule.RuleId == ruleId);
}

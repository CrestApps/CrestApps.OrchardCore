namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The faults of a run, as data: it can be listed, stored, and made smaller.
/// </summary>
/// <param name="Items">The faults.</param>
public sealed record FaultPlan(IReadOnlyList<PlannedFault> Items)
{
    /// <summary>
    /// Gets a plan in which nothing goes wrong.
    /// </summary>
    public static FaultPlan None { get; } = new([]);
}

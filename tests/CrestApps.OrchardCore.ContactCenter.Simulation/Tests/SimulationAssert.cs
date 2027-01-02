using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// What is asserted about a run.
/// </summary>
internal static class SimulationAssert
{
    /// <summary>
    /// Asserts that everything that always holds did, and shows the run when it didn't.
    /// </summary>
    /// <param name="world">The run.</param>
    public static void Holds(CallWorld world)
    {
        var result = world.GetResult();

        if (result.BrokenRules.Count > 0)
        {
            Assert.Fail($"""
                {string.Join('\n', result.BrokenRules.Select(rule => $"{rule.RuleId}: {rule.Message}"))}

                {Describe(world)}
                """);
        }
    }

    /// <summary>
    /// Writes a run down, without the events that say nothing.
    /// </summary>
    /// <param name="world">The run.</param>
    /// <returns>The events.</returns>
    /// <summary>
    /// Gets the only leg of a kind, and shows the run when there is none or more than one.
    /// </summary>
    /// <param name="world">The run.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The leg.</returns>
    public static SimulatedLeg Single(CallWorld world, LegKind kind)
    {
        var legs = world.Carrier.Legs.Where(leg => leg.Kind == kind).ToArray();

        if (legs.Length != 1)
        {
            Assert.Fail($"There are {legs.Length} legs of the kind {kind}.\n{Describe(world)}");
        }

        return legs[0];
    }

    public static string Describe(CallWorld world)
        => string.Join('\n', world.Trace.Entries.Where(IsInteresting).Select(entry => entry.ToString())
            .Concat(world.Log.Distinct().Select(error => $"error {error}")));

    private static bool IsInteresting(SimulationTraceEntry entry)
        => entry.Kind != "ran" || entry.Details is not ("heartbeat" or "minute");
}

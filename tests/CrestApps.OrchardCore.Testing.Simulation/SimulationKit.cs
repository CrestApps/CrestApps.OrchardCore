namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The version of the simulation kit.
/// </summary>
public static class SimulationKit
{
    /// <summary>
    /// The version of the kit. It changes when a stored seed or schedule would give another run, so that an old seed is
    /// refused instead of silently meaning something else.
    /// </summary>
    public const int Version = 1;
}

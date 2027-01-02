namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Thrown when a run can't go on, or never ends.
/// </summary>
public sealed class SimulationStuckException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationStuckException"/> class.
    /// </summary>
    /// <param name="message">Who waits, and since where.</param>
    public SimulationStuckException(string message)
        : base(message)
    {
    }
}

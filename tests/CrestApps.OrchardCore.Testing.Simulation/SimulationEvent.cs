namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Something that is going to happen at a moment of virtual time.
/// </summary>
public sealed class SimulationEvent
{
    internal SimulationEvent(DateTimeOffset at, string name, Func<CancellationToken, Task> action)
    {
        At = at;
        Name = name;
        Action = action;
    }

    /// <summary>
    /// Gets when it happens.
    /// </summary>
    public DateTimeOffset At { get; }

    /// <summary>
    /// Gets what happens, for the trace.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets a value indicating whether it no longer happens.
    /// </summary>
    public bool IsCanceled { get; private set; }

    internal Func<CancellationToken, Task> Action { get; }

    /// <summary>
    /// Makes sure it doesn't happen. An event that happened already isn't undone.
    /// </summary>
    public void Cancel()
        => IsCanceled = true;
}

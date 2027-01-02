namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// One thing that happened in a run.
/// </summary>
/// <param name="At">The virtual time.</param>
/// <param name="Kind">What kind of thing it was, such as <c>call.answered</c>.</param>
/// <param name="Details">What it was about.</param>
public sealed record SimulationTraceEntry(DateTimeOffset At, string Kind, string Details)
{
    /// <inheritdoc/>
    public override string ToString()
        => string.IsNullOrEmpty(Details) ? $"{At:yyyy-MM-dd HH:mm:ss.fff} {Kind}" : $"{At:yyyy-MM-dd HH:mm:ss.fff} {Kind} {Details}";
}

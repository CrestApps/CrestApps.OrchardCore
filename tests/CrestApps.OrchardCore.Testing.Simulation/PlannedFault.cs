namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A fault and where it happens.
/// </summary>
/// <param name="Point">Where.</param>
/// <param name="Fault">What.</param>
public sealed record PlannedFault(FaultPoint Point, Fault Fault)
{
    /// <inheritdoc/>
    public override string ToString()
        => $"{Point}: {Fault}";
}

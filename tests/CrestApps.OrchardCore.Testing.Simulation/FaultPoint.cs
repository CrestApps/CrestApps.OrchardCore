namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A place where a run may fail.
/// </summary>
/// <param name="Boundary">The boundary that is crossed, such as <c>carrier</c> or <c>database</c>.</param>
/// <param name="Name">What is done there, such as <c>webhook.hangup</c>.</param>
/// <param name="Hit">Which time it is done in the run, from 1.</param>
public sealed record FaultPoint(string Boundary, string Name, int Hit)
{
    /// <inheritdoc/>
    public override string ToString()
        => $"{Boundary}/{Name}#{Hit}";
}

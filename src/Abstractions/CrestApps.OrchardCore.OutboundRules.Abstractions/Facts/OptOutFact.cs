namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What the person said about being contacted.
/// </summary>
public sealed class OptOutFact
{
    /// <summary>
    /// Gets or sets the stops on record; empty when the person didn't say stop.
    /// </summary>
    public OptOutEntry[] Stops { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the person said something that may be a stop and nobody has read it yet.
    /// </summary>
    public bool IsWaitingToBeRead { get; set; }
}

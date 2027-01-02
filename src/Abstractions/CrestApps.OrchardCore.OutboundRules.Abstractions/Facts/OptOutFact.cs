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
}

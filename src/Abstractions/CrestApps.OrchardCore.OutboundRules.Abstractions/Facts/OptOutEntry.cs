namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// One stop.
/// </summary>
public sealed class OptOutEntry
{
    /// <summary>
    /// Gets or sets the channel the stop is for.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the purpose the stop is for; empty for every purpose.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets the name of the consent source that holds it.
    /// </summary>
    public string Source { get; set; }
}

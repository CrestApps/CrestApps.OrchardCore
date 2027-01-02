namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Chooses decisions.
/// </summary>
public class OutboundDecisionsListOptions
{
    /// <summary>
    /// Gets or sets the number to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets which decisions.
    /// </summary>
    public OutboundDecisionKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the source's key.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets from when.
    /// </summary>
    public OutboundDecisionPeriod Period { get; set; }
}

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Whether the platform may reach the number at all, whoever it belongs to.
/// </summary>
public sealed class DestinationFact
{
    /// <summary>
    /// Gets or sets a value indicating whether the number can be reached.
    /// </summary>
    public bool IsAllowed { get; set; }

    /// <summary>
    /// Gets or sets why not, such as <c>emergency</c>.
    /// </summary>
    public string Reason { get; set; }
}

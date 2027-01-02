namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.RequestedCallback"/>.
/// </summary>
public sealed class RequestedCallbackParameters
{
    /// <summary>
    /// Gets or sets how many days after it was asked for a callback counts as asked for.
    /// </summary>
    public int MaximumDays { get; set; }
}

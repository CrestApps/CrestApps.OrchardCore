namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// The rules a site's own lawyer reviewed, by the word of the administrators who said so. They are kept apart from the
/// settings, so nothing that imports settings can confirm a rule.
/// </summary>
public sealed class OutboundRuleConfirmations
{
    /// <summary>
    /// Gets or sets the confirmations, one for each rule.
    /// </summary>
    public OutboundRuleConfirmation[] Items { get; set; } = [];
}

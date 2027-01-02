using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// A decision that would be another one, as a row of the list.
/// </summary>
public sealed class OutboundAuditEntry
{
    /// <summary>
    /// Gets or sets what the check found.
    /// </summary>
    public OutboundAuditFinding Finding { get; set; }

    /// <summary>
    /// Gets or sets the decision, or nothing when it isn't kept any more.
    /// </summary>
    public OutboundDecisionRecord Decision { get; set; }
}

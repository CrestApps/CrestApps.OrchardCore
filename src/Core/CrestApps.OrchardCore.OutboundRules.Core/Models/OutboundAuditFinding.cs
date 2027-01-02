namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// One decision that would be another one. It names the decision only: who was contacted stays in the decision itself.
/// </summary>
public sealed class OutboundAuditFinding
{
    /// <summary>
    /// Gets or sets the identifier of the decision.
    /// </summary>
    public string DecisionId { get; set; }

    /// <summary>
    /// Gets or sets when it was decided.
    /// </summary>
    public DateTime DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the contact was made.
    /// </summary>
    public bool WasMade { get; set; }

    /// <summary>
    /// Gets or sets what was decided.
    /// </summary>
    public OutboundAuditAnswer Was { get; set; }

    /// <summary>
    /// Gets or sets what would be decided.
    /// </summary>
    public OutboundAuditAnswer Now { get; set; }
}

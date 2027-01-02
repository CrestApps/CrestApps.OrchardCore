using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Says what would happen if a number were contacted now, and when it could be.
/// </summary>
public sealed class OutboundNumberCheckResult
{
    /// <summary>
    /// Gets or sets what the rules say now.
    /// </summary>
    public OutboundDecision Decision { get; set; }

    /// <summary>
    /// Gets or sets the first moment every rule allows the contact: now, later, or <see langword="null"/> when waiting
    /// doesn't help.
    /// </summary>
    public DateTime? FirstAllowedUtc { get; set; }
}

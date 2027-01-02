using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// What a check of past decisions found.
/// </summary>
public sealed class OutboundAuditDetailsViewModel
{
    /// <summary>
    /// Gets or sets the check.
    /// </summary>
    public OutboundAudit Audit { get; set; }

    /// <summary>
    /// Gets or sets the names of the campaigns, by identifier.
    /// </summary>
    public IReadOnlyDictionary<string, string> Campaigns { get; set; }

    /// <summary>
    /// Gets or sets the decisions that would be different.
    /// </summary>
    public AdminListContext<OutboundAuditEntry> List { get; set; }
}

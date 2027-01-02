using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The checks of past decisions.
/// </summary>
public sealed class OutboundAuditsIndexViewModel
{
    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    public AdminListContext<OutboundAudit> List { get; set; }
}

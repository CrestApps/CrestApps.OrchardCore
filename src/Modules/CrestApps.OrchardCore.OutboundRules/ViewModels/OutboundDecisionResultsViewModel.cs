using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// What each rule said about a contact, and what was known.
/// </summary>
public class OutboundDecisionResultsViewModel
{
    /// <summary>
    /// Gets or sets the decision.
    /// </summary>
    public OutboundDecision Decision { get; set; }

    /// <summary>
    /// Gets or sets what was known.
    /// </summary>
    public IReadOnlyList<OutboundFactText> Facts { get; set; } = [];
}

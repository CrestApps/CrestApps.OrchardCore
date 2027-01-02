using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// A decision with its evidence.
/// </summary>
public class OutboundDecisionDetailsViewModel
{
    /// <summary>
    /// Gets or sets the decision.
    /// </summary>
    public OutboundDecisionRecord Record { get; set; }

    /// <summary>
    /// Gets or sets why the contact was refused or has to wait.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the time zones the person can be in.
    /// </summary>
    public IReadOnlyList<string> TimeZoneIds { get; set; } = [];

    /// <summary>
    /// Gets or sets what each rule said.
    /// </summary>
    public OutboundDecisionResultsViewModel Results { get; set; }
}

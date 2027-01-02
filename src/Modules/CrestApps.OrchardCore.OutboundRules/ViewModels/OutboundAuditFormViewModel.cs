using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Asks which past decisions to check, and with which rules.
/// </summary>
public class OutboundAuditFormViewModel
{
    /// <summary>
    /// Gets or sets the first day, in the user's time zone.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the last day, in the user's time zone.
    /// </summary>
    public DateOnly? To { get; set; }

    /// <summary>
    /// Gets or sets the only way of contact to check, or nothing for all.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets which rules are used.
    /// </summary>
    public OutboundAuditRules Rules { get; set; }

    /// <summary>
    /// Gets or sets the ways of contact to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets the form.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}

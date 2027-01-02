using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The list of decisions.
/// </summary>
public class OutboundDecisionsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search and the filters.
    /// </summary>
    public OutboundDecisionsListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the text to find is no phone number.
    /// </summary>
    [BindNever]
    public bool IsSearchInvalid { get; set; }

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<OutboundDecisionRecord> List { get; set; }
}

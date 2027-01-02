using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The list of rules.
/// </summary>
public class OutboundRulesIndexViewModel
{
    /// <summary>
    /// Gets or sets the search and the filters.
    /// </summary>
    public OutboundRulesListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<OutboundRuleEntry> List { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user can confirm a review.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets how many rules nobody reviewed.
    /// </summary>
    [BindNever]
    public int NotReviewed { get; set; }

    /// <summary>
    /// Gets or sets how many rules' review ran out.
    /// </summary>
    [BindNever]
    public int Expired { get; set; }
}

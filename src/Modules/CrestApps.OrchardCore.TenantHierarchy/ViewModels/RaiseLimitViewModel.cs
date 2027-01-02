using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The form that gives a child tenant a higher limit for a while.
/// </summary>
public class RaiseLimitViewModel
{
    /// <summary>
    /// Gets or sets the kind of limit.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the higher limit.
    /// </summary>
    public long? Limit { get; set; }

    /// <summary>
    /// Gets or sets the last day it applies.
    /// </summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the limits of the plan.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the child tenant.
    /// </summary>
    [BindNever]
    public ChildTenantInfo Info { get; set; }

    /// <summary>
    /// Gets or sets the words the screens use.
    /// </summary>
    [BindNever]
    public HierarchyLabels Labels { get; set; }

    /// <summary>
    /// Gets or sets the first day that can be chosen.
    /// </summary>
    [BindNever]
    public DateOnly Today { get; set; }
}

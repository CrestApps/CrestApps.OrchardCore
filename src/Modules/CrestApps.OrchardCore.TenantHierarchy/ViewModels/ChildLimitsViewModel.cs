using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The limits of a child tenant and what it uses of them.
/// </summary>
public class ChildLimitsViewModel
{
    /// <summary>
    /// Gets or sets the limits: one for each kind the child tenant counts or has, and those a person adds.
    /// </summary>
    public IList<ChildLimitRowViewModel> Rows { get; set; } = [];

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
    /// Gets or sets the day in the time zone of this site.
    /// </summary>
    [BindNever]
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets the plan, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public ChildTenantPlan Plan
        => Info?.Entry?.Plan;

    /// <summary>
    /// Gets a value indicating whether a module keeps the limits up to date, so a person can't change them here.
    /// </summary>
    [BindNever]
    public bool IsPlanManaged
        => !string.IsNullOrEmpty(Plan?.ManagedBy);
}

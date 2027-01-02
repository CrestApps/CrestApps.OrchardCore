using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The model of the screen that suspends a child tenant, or keeps one suspended.
/// </summary>
public class ChildTenantSuspendViewModel
{
    /// <summary>
    /// Gets or sets why the child tenant is suspended.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the child tenant is down for maintenance, which its visitors are told.
    /// </summary>
    public bool IsMaintenance { get; set; }

    /// <summary>
    /// Gets or sets the child tenant.
    /// </summary>
    [BindNever]
    public ChildTenantInfo Info { get; set; }

    /// <summary>
    /// Gets or sets the labels of the parent.
    /// </summary>
    [BindNever]
    public HierarchyLabels Labels { get; set; }
}

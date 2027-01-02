using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewComponents;

/// <summary>
/// The child tenants a record owns, as its page shows them.
/// </summary>
public class OwnerChildTenantsViewModel
{
    /// <summary>
    /// Gets or sets the child tenants.
    /// </summary>
    public IReadOnlyList<ChildTenantInfo> ChildTenants { get; set; } = [];

    /// <summary>
    /// Gets or sets the labels of the parent.
    /// </summary>
    public HierarchyLabels Labels { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may edit child tenants.
    /// </summary>
    public bool CanManage { get; set; }
}

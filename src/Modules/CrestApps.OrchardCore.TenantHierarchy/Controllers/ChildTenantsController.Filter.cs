using System.Security.Claims;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

// The list's search, state filter and sort.
public sealed partial class ChildTenantsController
{
    private static IEnumerable<ChildTenantInfo> Filter(IEnumerable<ChildTenantInfo> items, ChildTenantListOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            var search = options.Search.Trim();
            items = items.Where(item =>
                (item.Entry.DisplayName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.Entry.Host?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.Entry.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        items = options.State switch
        {
            ChildTenantStateFilter.Running => items.Where(item => item.State == ChildTenantRuntimeState.Running && item.Entry.Status == ChildTenantStatus.Ready),
            ChildTenantStateFilter.Suspended => items.Where(item => item.State == ChildTenantRuntimeState.Suspended && item.Entry.Status == ChildTenantStatus.Ready),
            ChildTenantStateFilter.SettingUp => items.Where(item => item.Entry.Status == ChildTenantStatus.Provisioning || item.State == ChildTenantRuntimeState.Initializing),
            ChildTenantStateFilter.Failed => items.Where(item => item.Entry.Status == ChildTenantStatus.Failed),
            ChildTenantStateFilter.PendingRemoval => items.Where(item => item.Entry.Status is ChildTenantStatus.PendingRemoval or ChildTenantStatus.Removing),
            ChildTenantStateFilter.ChangedByPlatform => items.Where(item => item.State == ChildTenantRuntimeState.ChangedByPlatform),
            _ => items,
        };

        return options.OrderBy switch
        {
            ChildTenantSort.Newest => items.OrderByDescending(item => item.Entry.CreatedUtc),
            ChildTenantSort.State => items.OrderBy(item => item.State).ThenBy(item => item.Entry.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => items.OrderBy(item => item.Entry.DisplayName, StringComparer.CurrentCultureIgnoreCase),
        };
    }
}

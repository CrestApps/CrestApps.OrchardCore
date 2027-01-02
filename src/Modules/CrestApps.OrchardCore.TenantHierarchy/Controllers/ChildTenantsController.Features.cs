using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <content>
/// The features a child tenant has on.
/// </content>
public sealed partial class ChildTenantsController
{
    /// <summary>
    /// Shows the features of a child tenant.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    [Admin("children/{id}/features", "TenantHierarchyChildrenFeatures")]
    public async Task<IActionResult> Features(string id)
    {
        if (!IsParent() || !await AuthorizeAsync(TenantHierarchyPermissions.ManageChildFeatures))
        {
            return Forbid();
        }

        var info = await _broker.GetChildAsync(id);

        if (info is null || info.State == ChildTenantRuntimeState.ChangedByPlatform)
        {
            return NotFound();
        }

        var features = info.State == ChildTenantRuntimeState.Running
            ? await _broker.GetChildFeaturesAsync(id)
            : [];

        // One row per feature, category by category, searched as you type by the list-management script.
        return View(new ChildTenantFeaturesViewModel
        {
            Info = info,
            List = new AdminListContext<ChildFeatureListItem>
            {
                Source = features.GroupBy(feature => feature.Category)
                    .SelectMany(category => category)
                    .Select(feature => new ChildFeatureListItem { Feature = feature, EntryId = id })
                    .ToList(),
                ShowSelectAll = false,
            },
            EnabledCount = features.Count(feature => feature.IsEnabled),
            Labels = _labelsProvider.GetLabels(),
        });
    }

    /// <summary>
    /// Enables or disables features of a child tenant.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="featureIds">The feature identifiers.</param>
    /// <param name="enable"><see langword="true"/> to enable the features, <see langword="false"/> to disable them.</param>
    [HttpPost]
    [ActionName(nameof(Features))]
    [Admin("children/{id}/features", "TenantHierarchyChildrenFeatures")]
    public async Task<IActionResult> FeaturesPost(string id, string[] featureIds, bool enable)
    {
        if (!IsParent() || !await AuthorizeAsync(TenantHierarchyPermissions.ManageChildFeatures))
        {
            return Forbid();
        }

        var result = await _manager.SetFeaturesAsync(id, featureIds ?? [], enable);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(enable
                ? H["The features were enabled."]
                : H["The features were disabled."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);
        }

        return RedirectToAction(nameof(Features), new { id });
    }
}

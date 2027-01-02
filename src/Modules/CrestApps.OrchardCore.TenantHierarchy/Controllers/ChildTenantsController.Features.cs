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

    // The profiles decide whether the form has a plan, so they are read before the form is.
    private async Task PopulatePlanAsync(ChildTenantEditViewModel model)
    {
        var profiles = (await _broker.GetFeatureProfilesAsync(HttpContext.RequestAborted)).ToList();
        var current = model.Plan?.FeatureProfile;

        // One the platform took away from the parent is still shown, or saving the form would change it silently.
        if (!string.IsNullOrEmpty(current) && !profiles.Any(profile => string.Equals(profile.Id, current, StringComparison.Ordinal)))
        {
            profiles.Add(new TenantFeatureProfile(current, current));
        }

        model.FeatureProfiles = [.. profiles.OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase).Select(profile => new SelectListItem(profile.Name, profile.Id))];

        if (model.Info is { State: ChildTenantRuntimeState.Running, Entry.Status: ChildTenantStatus.Ready } && !string.IsNullOrEmpty(current))
        {
            model.FeaturesOutsidePlan = [.. (await _broker.GetChildFeaturesAsync(model.EntryId)).Where(feature => feature.IsOutsidePlan)];
        }
    }
}

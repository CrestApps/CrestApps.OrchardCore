using System.Security.Cryptography;
using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Environment.Shell.Removing;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

public sealed partial class TenantHierarchyBroker
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChildFeatureInfo>> GetChildFeaturesAsync(string entryId)
    {
        EnsureParent();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null || !child.IsRunning())
        {
            return [];
        }

        return await InScopeAsync<IReadOnlyList<ChildFeatureInfo>>(child, async services =>
        {
            var featuresManager = services.GetRequiredService<IShellFeaturesManager>();
            var available = (await featuresManager.GetAvailableFeaturesAsync()).ToList();
            var enabled = (await featuresManager.GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
            var alwaysEnabled = (await featuresManager.GetAlwaysEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);

            var outsidePlan = await GetFeaturesOutsidePlanAsync(services, featuresManager, available);
            var outsidePlanIds = outsidePlan.Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);

            return available
                .Where(feature => !IsTheme(feature) && !feature.EnabledByDependencyOnly && !feature.DefaultTenantOnly)
                .Concat(outsidePlan)
                .Select(feature => new ChildFeatureInfo
                {
                    Id = feature.Id,
                    Name = string.IsNullOrEmpty(feature.Name) ? feature.Id : feature.Name,
                    Category = string.IsNullOrEmpty(feature.Category) ? "Uncategorized" : feature.Category,
                    Description = feature.Description,
                    IsEnabled = enabled.Contains(feature.Id),
                    IsAlwaysEnabled = alwaysEnabled.Contains(feature.Id),
                    IsOutsidePlan = outsidePlanIds.Contains(feature.Id),
                    Dependencies = feature.Dependencies ?? [],
                })
                .OrderBy(feature => feature.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(feature => feature.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }) ?? [];
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> SetChildFeaturesAsync(string entryId, IEnumerable<string> featureIds, bool enable)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationSetFeatures, entryId, () => SetChildFeaturesCoreAsync(entryId, featureIds, enable));

    private async Task<TenantHierarchyResult> SetChildFeaturesCoreAsync(string entryId, IEnumerable<string> featureIds, bool enable)
    {
        ArgumentNullException.ThrowIfNull(featureIds);

        EnsureParent();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        if (!child.IsRunning())
        {
            return TenantHierarchyResult.Failure(S["The features of a {0} can only be changed while it is running.", GetChildLabel()]);
        }

        var ids = featureIds.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

        if (ids.Count == 0)
        {
            return TenantHierarchyResult.Success;
        }

        var changed = await InScopeAsync(child, async services =>
        {
            var featuresManager = services.GetRequiredService<IShellFeaturesManager>();

            // Only the features the child may enable can be changed, so blocked features never get through and the
            // forced Child feature, which is never available, can never be disabled.
            var valid = (await featuresManager.GetAvailableFeaturesAsync()).ToList();
            var available = valid
                .Where(feature => ids.Contains(feature.Id) && !IsTheme(feature) && !feature.DefaultTenantOnly)
                .ToList();

            if (!enable)
            {
                // What the plan no longer includes can still be turned off.
                available.AddRange((await GetFeaturesOutsidePlanAsync(services, featuresManager, valid)).Where(feature => ids.Contains(feature.Id)));
            }

            if (enable)
            {
                await featuresManager.EnableFeaturesAsync(available, force: true);
            }
            else
            {
                var alwaysEnabled = (await featuresManager.GetAlwaysEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
                await featuresManager.DisableFeaturesAsync(available.Where(feature => !alwaysEnabled.Contains(feature.Id)), force: true);
            }

            return available.Count;
        });

        return changed > 0
            ? TenantHierarchyResult.Success
            : TenantHierarchyResult.Failure(S["None of the selected features can be changed."]);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetChildRolesAsync(string entryId)
    {
        EnsureParent();

        var roles = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<ChildTenantEntry> entries;

        if (string.IsNullOrEmpty(entryId))
        {
            foreach (var role in _defaultRoles)
            {
                roles.Add(role);
            }

            entries = (await GetEntryStore().ListAsync())
                .Where(entry => entry.Status == ChildTenantStatus.Ready)
                .OrderByDescending(entry => entry.CreatedUtc)
                .Take(MaxRoleCatalogChildren);
        }
        else
        {
            var entry = await GetEntryStore().FindByEntryIdAsync(entryId);
            entries = entry is null ? [] : [entry];
        }

        foreach (var entry in entries)
        {
            var (_, child) = await ResolveChildAsync(entry);

            if (child is null || !child.IsRunning())
            {
                continue;
            }

            var childRoles = await InScopeAsync(child, async services =>
            {
                var roleService = services.GetService<IRoleService>();

                return roleService is null
                    ? []
                    : (await roleService.GetRolesAsync()).Select(role => role.RoleName).ToArray();
            });

            foreach (var role in childRoles ?? [])
            {
                if (!_systemRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
                {
                    roles.Add(role);
                }
            }
        }

        return roles.ToList();
    }

    private static bool IsTheme(IFeatureInfo feature)
    {
        return string.Equals(feature.Extension?.Manifest?.Type, "Theme", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(feature.Id, feature.Extension.Id, StringComparison.Ordinal);
    }

    // The features that are on and that the feature profile of the child tenant doesn't allow. What the hierarchy itself blocks
    // is not one of them: nobody chose it, and the features page never shows it.
    private static async Task<List<IFeatureInfo>> GetFeaturesOutsidePlanAsync(
        IServiceProvider services,
        IShellFeaturesManager featuresManager,
        IEnumerable<IFeatureInfo> available)
    {
        var settings = services.GetRequiredService<ShellSettings>();

        if (string.IsNullOrEmpty(settings[TenantHierarchyConstants.SettingsKeys.FeatureProfile]))
        {
            return [];
        }

        var availableIds = available.Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
        var alwaysEnabled = (await featuresManager.GetAlwaysEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);

        return (await featuresManager.GetEnabledFeaturesAsync())
            .Where(feature => !availableIds.Contains(feature.Id) &&
                !alwaysEnabled.Contains(feature.Id) &&
                !IsTheme(feature) &&
                !feature.EnabledByDependencyOnly &&
                !feature.DefaultTenantOnly &&
                TenantHierarchyFeatureValidationProvider.IsFeatureValid(settings, feature.Id))
            .ToList();
    }
}

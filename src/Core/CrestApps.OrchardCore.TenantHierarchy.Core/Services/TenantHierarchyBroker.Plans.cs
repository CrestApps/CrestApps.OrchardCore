using CrestApps.OrchardCore.SiteLimits.Services;
using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// The plans of child tenants: what they may use and how much of it.
/// </summary>
public sealed partial class TenantHierarchyBroker
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<TenantFeatureProfile>> GetFeatureProfilesAsync(CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var allowed = _shellSettings.GetParentPolicy().FeatureProfiles;

        if (allowed.Length == 0)
        {
            return [];
        }

        var known = await ListKnownFeatureProfilesAsync(cancellationToken);

        return
        [
            .. allowed
                .Select(id => FeatureProfileNames.Resolve(id, known))
                .Where(profile => profile is not null)
                .DistinctBy(profile => profile.Id, StringComparer.Ordinal),
        ];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChildTenantUsage>> GetChildUsageAsync(string entryId, IReadOnlyCollection<KeyValuePair<string, long>> amounts = null, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null || !child.IsRunning())
        {
            return [];
        }

        return await InScopeAsync<IReadOnlyList<ChildTenantUsage>>(child, async services =>
        {
            // The feature is on in every child tenant with a plan.
            if (services.GetService<ISiteLimitService>() is not { } limits)
            {
                return [];
            }

            var meters = services.GetServices<ISiteUsageMeter>().ToDictionary(meter => meter.Kind, StringComparer.OrdinalIgnoreCase);

            return
            [
                .. from usage in await limits.MeasureAllAsync(cancellationToken)
                   where meters.ContainsKey(usage.Kind)
                   let meter = meters[usage.Kind]
                   select new ChildTenantUsage(meter.Kind, meter.DisplayName, meter.Description, usage.Used is { } used ? meter.Format(used) : null)
                   {
                       Amount = usage.Used,
                       Texts = (amounts ?? [])
                           .Where(amount => string.Equals(amount.Key, meter.Kind, StringComparison.OrdinalIgnoreCase))
                           .Select(amount => amount.Value)
                           .Distinct()
                           .ToDictionary(amount => amount, meter.Format),
                   },
            ];
        }) ?? [];
    }

    /// <inheritdoc/>
    public async Task<TenantHierarchyResult> CheckPlanAsync(ChildTenantPlan plan, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        return (await PreparePlanAsync(plan, cancellationToken)).Result;
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> SetChildPlanAsync(string entryId, ChildTenantPlan plan, CancellationToken cancellationToken = default)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationSetPlan, entryId, () => SetChildPlanCoreAsync(entryId, plan, cancellationToken));

    private async Task<TenantHierarchyResult> SetChildPlanCoreAsync(string entryId, ChildTenantPlan plan, CancellationToken cancellationToken)
    {
        EnsureParent();

        var (result, prepared) = await PreparePlanAsync(plan, cancellationToken);

        if (!result.Succeeded)
        {
            return result;
        }

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        var store = GetEntryStore();
        entry.Plan = prepared;
        await store.SaveAsync(entry);

        TenantHierarchySettingsWriter.WritePlan(child, prepared);
        await UpdateSettingsAsync(store, entry, child);

        return TenantHierarchyResult.Success;
    }

    // The plan as it is written, with the exact name of its feature profile, or why it is refused.
    private async Task<(TenantHierarchyResult Result, ChildTenantPlan Plan)> PreparePlanAsync(ChildTenantPlan plan, CancellationToken cancellationToken)
    {
        var prepared = ChildTenantPlanRules.Normalize(plan);

        if (prepared is null)
        {
            return (TenantHierarchyResult.Success, null);
        }

        if (!ChildTenantPlanRules.IsValid(prepared))
        {
            return (TenantHierarchyResult.Failure(S["The plan has a name, a limit or an exception that can't be used."]), null);
        }

        if (prepared.FeatureProfile is not null)
        {
            var exact = FeatureProfileNames.Resolve(prepared.FeatureProfile, await GetFeatureProfilesAsync(cancellationToken));

            if (exact is null)
            {
                return (TenantHierarchyResult.Failure(S["The feature profile '{0}' does not exist, or the platform administrator does not allow it here.", prepared.FeatureProfile]), null);
            }

            prepared.FeatureProfile = exact.Id;
        }

        return (TenantHierarchyResult.Success, prepared);
    }

    // Orchard Core keeps the feature profiles of every tenant in the Default tenant.
    private async Task<IReadOnlyList<TenantFeatureProfile>> ListKnownFeatureProfilesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_shellHost.TryGetSettings(ShellSettings.DefaultShellName, out var platform) || !platform.IsRunning())
        {
            return [];
        }

        return await InScopeAsync<IReadOnlyList<TenantFeatureProfile>>(platform, async services =>
            services.GetService<IFeatureProfilesService>() is { } profiles
                ? [.. (await profiles.GetFeatureProfilesAsync()).Select(profile => new TenantFeatureProfile(profile.Key, string.IsNullOrWhiteSpace(profile.Value?.Name) ? profile.Key : profile.Value.Name))]
                : []) ?? [];
    }
}

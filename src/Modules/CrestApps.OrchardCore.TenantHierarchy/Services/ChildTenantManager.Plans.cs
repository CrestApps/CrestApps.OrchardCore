using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// What child tenants may use.
/// </summary>
public sealed partial class ChildTenantManager
{
    /// <summary>
    /// Sets the plan of a child tenant. A plan that a module keeps up to date is changed by that module only.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="plan">The plan, or <see langword="null"/> to take it away.</param>
    public async Task<ChildTenantStateChange> SetPlanAsync(string entryId, ChildTenantPlan plan)
    {
        var changed = false;
        ChildTenantSuspension suspension = null;
        IReadOnlyList<string> outside = [];

        var result = await WithChildAsync(entryId, async info =>
        {
            suspension = info.Suspension;
            (var change, changed, outside) = await SetPlanLockedAsync(info, plan);

            return change;
        });

        return new ChildTenantStateChange(result, changed, suspension, outside);
    }

    private async Task<(TenantHierarchyResult Result, bool Changed, IReadOnlyList<string> Outside)> SetPlanLockedAsync(ChildTenantInfo info, ChildTenantPlan plan)
    {
        plan = ChildTenantPlanRules.Normalize(plan);

        var entry = info.Entry;
        var previous = entry.Plan;

        if (ChildTenantPlan.AreSame(previous, plan))
        {
            return (TenantHierarchyResult.Success, false, await ListFeaturesOutsidePlanAsync(info));
        }

        if (GetChangeRefusal(info) is { } refusal)
        {
            return (refusal, false, []);
        }

        if (!string.IsNullOrEmpty(previous?.ManagedBy) && !string.Equals(previous.ManagedBy, plan?.ManagedBy, StringComparison.Ordinal))
        {
            return (TenantHierarchyResult.Failure(S["The plan is kept up to date by {0}. Change it there.", previous.ManagedBy]), false, []);
        }

        var entryId = entry.EntryId;
        var result = await _broker.SetChildPlanAsync(entryId, plan);

        if (!result.Succeeded)
        {
            return (result, false, []);
        }

        var outside = await ListFeaturesOutsidePlanAsync(info);
        var profiles = await _broker.GetFeatureProfilesAsync();
        string details = S["Plan: {0} → {1}", DescribePlan(previous, profiles), DescribePlan(plan, profiles)];

        if (outside.Count > 0)
        {
            details = $"{details}. {S["Still on, but not included: {0}", string.Join(", ", outside)]}";
        }

        await RecordAsync(HierarchyAuditEventNames.PlanChanged, await _entryStore.FindByEntryIdAsync(entryId) ?? entry, details);

        return (TenantHierarchyResult.Success, true, outside);
    }

    private async Task<IReadOnlyList<string>> ListFeaturesOutsidePlanAsync(ChildTenantInfo info)
        => info.State == ChildTenantRuntimeState.Running && info.Entry.Status == ChildTenantStatus.Ready
            ? [.. (await _broker.GetChildFeaturesAsync(info.Entry.EntryId)).Where(feature => feature.IsOutsidePlan).Select(feature => feature.Id)]
            : [];

    private string DescribePlan(ChildTenantPlan plan, IReadOnlyList<TenantFeatureProfile> profiles)
    {
        if (plan is null)
        {
            return S["none"];
        }

        var profile = plan.FeatureProfile is null ? null : FeatureProfileNames.Resolve(plan.FeatureProfile, profiles)?.Name ?? plan.FeatureProfile;
        var name = plan.Name ?? plan.PlanId ?? profile ?? S["limits only"];

        return profile is null || string.Equals(name, profile, StringComparison.Ordinal)
            ? name
            : $"{name} ({profile})";
    }
}

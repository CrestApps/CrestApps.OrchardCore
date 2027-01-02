using System.Globalization;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// How much child tenants may use.
/// </summary>
public sealed partial class ChildTenantManager
{
    /// <summary>
    /// Replaces the limits of a child tenant. A plan that a module keeps up to date has the limits that module gives it.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="limits">The limits, by kind. A kind that is not listed has no limit.</param>
    public Task<TenantHierarchyResult> SetLimitsAsync(string entryId, IReadOnlyDictionary<string, long> limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        return ChangePlanAsync(entryId, plan =>
        {
            if (!string.IsNullOrEmpty(plan.ManagedBy))
            {
                return TenantHierarchyResult.Failure(S["The plan is kept up to date by {0}. Change it there.", plan.ManagedBy]);
            }

            plan.Limits = new Dictionary<string, long>(limits, StringComparer.OrdinalIgnoreCase);

            // What has no limit can't have a higher one.
            plan.Exceptions.RemoveAll(exception => !plan.Limits.ContainsKey(exception.Kind));

            return TenantHierarchyResult.Success;
        });
    }

    /// <summary>
    /// Gives a child tenant a higher limit for a while, also when a module keeps its plan up to date. It replaces an exception of the
    /// same kind, and those that ended are forgotten; the activity log keeps them.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="exception">The exception.</param>
    /// <param name="today">The day it is granted.</param>
    public Task<TenantHierarchyResult> RaiseLimitAsync(string entryId, ChildTenantLimitException exception, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return ChangePlanAsync(entryId, plan =>
        {
            if (exception.Kind is null || !plan.Limits.TryGetValue(exception.Kind, out var limit))
            {
                return TenantHierarchyResult.Failure(S["Choose one of the limits of the plan."]);
            }

            if (exception.Limit <= limit)
            {
                return TenantHierarchyResult.Failure(S["Enter more than the {0} of the plan.", limit.ToString("N0", CultureInfo.CurrentCulture)]);
            }

            if (exception.EndsOn < today)
            {
                return TenantHierarchyResult.Failure(S["Choose today or a later day."]);
            }

            if (string.IsNullOrWhiteSpace(exception.Reason))
            {
                return TenantHierarchyResult.Failure(S["Enter why the limit is higher for a while."]);
            }

            plan.Exceptions.RemoveAll(other => other.EndsOn < today || string.Equals(other.Kind, exception.Kind, StringComparison.OrdinalIgnoreCase));
            plan.Exceptions.Add(exception);

            return TenantHierarchyResult.Success;
        });
    }

    /// <summary>
    /// Ends a higher limit before its last day.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="kind">The kind of limit.</param>
    public Task<TenantHierarchyResult> EndRaisedLimitAsync(string entryId, string kind)
        => ChangePlanAsync(entryId, plan => plan.Exceptions.RemoveAll(exception => string.Equals(exception.Kind, kind, StringComparison.OrdinalIgnoreCase)) > 0
            ? TenantHierarchyResult.Success
            : TenantHierarchyResult.Failure(S["This limit isn't higher for a while anymore."]));

    // The plan is read and written under the lock of the child tenant, so two people don't undo each other.
    private Task<TenantHierarchyResult> ChangePlanAsync(string entryId, Func<ChildTenantPlan, TenantHierarchyResult> change)
        => WithChildAsync(entryId, async info =>
        {
            var plan = info.Entry.Plan?.Clone() ?? new ChildTenantPlan();
            var result = change(plan);

            return result.Succeeded ? (await SetPlanLockedAsync(info, plan)).Result : result;
        });

    private string DescribeLimits(ChildTenantPlan previous, ChildTenantPlan plan)
    {
        var before = previous?.Limits ?? [];
        var after = plan?.Limits ?? [];
        var changes = new List<string>();

        foreach (var kind in before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var was = before.TryGetValue(kind, out var old) ? Number(old) : S["no limit"].Value;
            var now = after.TryGetValue(kind, out var current) ? Number(current) : S["no limit"].Value;

            if (was != now)
            {
                changes.Add(S["{0}: {1} → {2}", kind, was, now]);
            }
        }

        var raised = previous?.Exceptions ?? [];

        changes.AddRange((plan?.Exceptions ?? [])
            .Where(exception => !raised.Exists(other => Same(other, exception)))
            .Select(exception => S["{0}: {1} until {2} ({3})", exception.Kind, Number(exception.Limit), exception.EndsOn.ToString("d", CultureInfo.CurrentCulture), exception.Reason].Value));
        changes.AddRange(raised
            .Where(exception => plan?.Exceptions.Exists(other => string.Equals(other.Kind, exception.Kind, StringComparison.OrdinalIgnoreCase)) != true)
            .Select(exception => S["{0}: no longer {1}", exception.Kind, Number(exception.Limit)].Value));

        return string.Join("; ", changes);

        static bool Same(ChildTenantLimitException left, ChildTenantLimitException right)
            => string.Equals(left.Kind, right.Kind, StringComparison.OrdinalIgnoreCase) && left.Limit == right.Limit && left.EndsOn == right.EndsOn && left.Reason == right.Reason;

        static string Number(long value)
            => value.ToString("N0", CultureInfo.CurrentCulture);
    }
}

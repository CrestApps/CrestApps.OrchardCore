using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// Reads the limits of this site's plan. They are in the settings of the tenant, which the site itself can't change.
/// </summary>
public sealed class SitePlanLimits
{
    private readonly ShellSettings _shellSettings;
    private readonly SiteCalendar _calendar;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitePlanLimits"/> class.
    /// </summary>
    /// <param name="shellSettings">The settings of this tenant.</param>
    /// <param name="calendar">Tells the day in the site's time zone.</param>
    public SitePlanLimits(ShellSettings shellSettings, SiteCalendar calendar)
    {
        _shellSettings = shellSettings;
        _calendar = calendar;
    }

    /// <summary>
    /// Returns the plan of this site, or <see langword="null"/> when it has none.
    /// </summary>
    public ChildTenantPlan GetPlan()
        => _shellSettings.GetChildTenantPlan();

    /// <summary>
    /// Returns the kinds the plan limits.
    /// </summary>
    public IReadOnlyList<string> GetKinds()
        => GetPlan() is { } plan
            ? [.. plan.Limits.Keys.Concat(plan.Exceptions.Select(exception => exception.Kind)).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];

    /// <summary>
    /// Returns the limit that applies today. An exception applies through its last day, and only raises the limit.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <returns>The limit, or <see langword="null"/> when there is none, and the exception that gives it.</returns>
    public async Task<(long? Limit, SiteLimitException Exception)> GetLimitAsync(string kind)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        // Something the plan doesn't limit can't be raised either.
        if (GetPlan() is not { } plan || !plan.Limits.TryGetValue(kind, out var limit))
        {
            return (null, null);
        }

        if (!plan.Exceptions.Exists(exception => IsFor(exception, kind)))
        {
            return (limit, null);
        }

        var today = await _calendar.GetTodayAsync();
        var raised = plan.Exceptions
            .Where(exception => IsFor(exception, kind) && exception.EndsOn >= today && exception.Limit > limit)
            .MaxBy(exception => exception.Limit);

        return raised is null ? (limit, null) : (raised.Limit, new SiteLimitException(raised.EndsOn, raised.Reason));
    }

    private static bool IsFor(ChildTenantLimitException exception, string kind)
        => string.Equals(exception.Kind, kind, StringComparison.OrdinalIgnoreCase);
}

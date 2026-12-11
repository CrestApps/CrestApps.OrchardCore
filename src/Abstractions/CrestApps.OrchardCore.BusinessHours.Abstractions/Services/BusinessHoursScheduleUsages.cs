namespace CrestApps.OrchardCore.BusinessHours.Services;

/// <summary>
/// Reads every <see cref="IBusinessHoursScheduleUsageProvider"/> at once, so the schedules page, the AI tools and any
/// other place that deletes a schedule refuse it the same way.
/// </summary>
public static class BusinessHoursScheduleUsages
{
    /// <summary>
    /// Lists the records of every module that use a schedule.
    /// </summary>
    /// <param name="providers">The registered usage providers.</param>
    /// <param name="scheduleId">The schedule's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A name for each record that uses it, each once; empty when none does.</returns>
    public static async Task<IReadOnlyList<string>> GetUsagesAsync(this IEnumerable<IBusinessHoursScheduleUsageProvider> providers, string scheduleId, CancellationToken cancellationToken = default)
    {
        if (providers is null || string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        var usages = new List<string>();

        foreach (var provider in providers)
        {
            foreach (var usage in await provider.GetUsagesAsync(scheduleId, cancellationToken) ?? [])
            {
                if (!string.IsNullOrWhiteSpace(usage) && !usages.Contains(usage, StringComparer.Ordinal))
                {
                    usages.Add(usage);
                }
            }
        }

        return usages;
    }
}

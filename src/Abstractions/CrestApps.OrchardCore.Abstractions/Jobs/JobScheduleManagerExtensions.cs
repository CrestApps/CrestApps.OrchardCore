using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Jobs;

/// <summary>
/// Turns the schedule a job declares on and off.
/// </summary>
public static class JobScheduleManagerExtensions
{
    /// <summary>
    /// Turns the schedule a job declares on or off. It does nothing when the schedule already is, or doesn't exist yet.
    /// </summary>
    /// <param name="schedules">The schedules.</param>
    /// <param name="jobName">The name of the job, which its declared schedule has too.</param>
    /// <param name="enabled">Whether the job runs on its schedule.</param>
    /// <returns><see langword="true"/> when the schedule was changed.</returns>
    public static async Task<bool> SetEnabledAsync(this IJobScheduleManager schedules, string jobName, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(schedules);
        ArgumentException.ThrowIfNullOrEmpty(jobName);

        var schedule = await schedules.GetAsync(jobName);

        if (schedule is null || schedule.IsEnabled == enabled)
        {
            return false;
        }

        schedule.IsEnabled = enabled;
        await schedules.SaveAsync(schedule);

        return true;
    }
}

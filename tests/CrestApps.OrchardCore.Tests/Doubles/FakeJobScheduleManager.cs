using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// The schedules of jobs, kept in memory. Every job starts with a schedule that is on.
/// </summary>
internal sealed class FakeJobScheduleManager : IJobScheduleManager
{
    private readonly Dictionary<string, JobSchedule> _schedules;

    public FakeJobScheduleManager(params string[] jobNames)
    {
        _schedules = jobNames.ToDictionary(name => name, name => new JobSchedule { ScheduleId = name, JobName = name, Cron = "* * * * *", IsEnabled = true }, StringComparer.Ordinal);
    }

    public int Saves { get; private set; }

    public bool IsEnabled(string jobName)
        => _schedules[jobName].IsEnabled;

    public Task<IReadOnlyList<JobSchedule>> ListAsync()
        => Task.FromResult<IReadOnlyList<JobSchedule>>([.. _schedules.Values]);

    public Task<JobSchedule> GetAsync(string scheduleId)
        => Task.FromResult(_schedules.GetValueOrDefault(scheduleId));

    public Task SaveAsync(JobSchedule schedule)
    {
        Saves++;
        _schedules[schedule.ScheduleId] = schedule;

        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string scheduleId)
        => Task.FromResult(_schedules.Remove(scheduleId));

    public bool IsValidCron(string cron)
        => true;

    public bool IsValidTimeZone(string timeZoneId)
        => true;
}

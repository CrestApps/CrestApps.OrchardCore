using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks.Services;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// The background tasks that became jobs, whose settings the jobs start with.
/// </summary>
public sealed class BackgroundTaskReplacementOptions
{
    /// <summary>
    /// Gets the full type name of the background task each job replaced, by the name of the job.
    /// </summary>
    public IDictionary<string, string> Tasks { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Gives a job that replaced a background task the schedule the task had, when someone had changed it or turned the task
/// off under <b>Tools</b> > <b>Background tasks</b>. Orchard Core would create it with its default schedule, turned on,
/// so a site that had stopped charging saved cards would charge them again after the upgrade.
/// </summary>
/// <remarks>
/// It runs each time the tenant starts, once its migrations are done and before a job can run, so a feature turned on
/// long after the upgrade is covered as well. A job that has a schedule keeps it: only the first start after the upgrade
/// creates one. An error stops the tenant from starting, and the next request tries again: going on would turn the job on.
/// </remarks>
internal sealed class BackgroundTaskReplacementTenantEvents : ModularTenantEvents
{
    private readonly IServiceProvider _serviceProvider;
    private readonly BackgroundTaskReplacementOptions _options;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public BackgroundTaskReplacementTenantEvents(
        IServiceProvider serviceProvider,
        IOptions<BackgroundTaskReplacementOptions> options,
        IClock clock,
        ILogger<BackgroundTaskReplacementTenantEvents> logger)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task ActivatedAsync()
    {
        // Without its feature, the settings of the background tasks weren't applied either.
        var tasks = _serviceProvider.GetService<BackgroundTaskManager>();
        var schedules = _serviceProvider.GetService<IJobScheduleManager>();

        if (tasks is null || schedules is null)
        {
            return;
        }

        var settings = (await tasks.GetDocumentAsync()).Settings;

        if (settings.Count == 0)
        {
            return;
        }

        foreach (var (jobName, taskName) in _options.Tasks)
        {
            // A schedule that a job declares has the name of the job.
            if (!settings.TryGetValue(taskName, out var task) || await schedules.GetAsync(jobName) is not null)
            {
                continue;
            }

            var descriptor = _serviceProvider.GetRequiredService<IOptions<JobOptions>>().Value.Find(jobName);

            if (descriptor is null)
            {
                continue;
            }

            var cron = task.Schedule;

            if (!schedules.IsValidCron(cron))
            {
                _logger.LogWarning("The schedule of the background task '{TaskName}' is not valid, so the job '{JobName}' that replaced it has its default one.", taskName, jobName);
                cron = descriptor.Schedule;
            }

            await schedules.SaveAsync(new JobSchedule
            {
                ScheduleId = descriptor.Name,
                JobName = descriptor.Name,
                Cron = cron,
                IsEnabled = task.Enable,
                IsDeclared = true,
                CreatedUtc = _clock.UtcNow,
            });

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("The job '{JobName}' has the settings of the background task '{TaskName}' it replaced. It is turned {State}.", jobName, taskName, task.Enable ? "on" : "off");
            }
        }
    }
}

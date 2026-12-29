using CrestApps.Core.Support;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// Recalculates a project's schedule under the project's lock: it reads the project and its tasks again inside the
/// lock, schedules them, and saves only the tasks whose dates, slack or flags changed, with the phase rollups, in one
/// session. A refused network (a cycle) changes nothing.
/// </summary>
public sealed class ProjectScheduleService : IProjectScheduleService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly ProjectStore _projects;
    private readonly ProjectTaskStore _tasks;
    private readonly IProjectScheduler _scheduler;
    private readonly ProjectCalendarResolver _calendars;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<IProjectObserver> _observers;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectScheduleService"/> class.
    /// </summary>
    public ProjectScheduleService(
        ProjectStore projects,
        ProjectTaskStore tasks,
        IProjectScheduler scheduler,
        ProjectCalendarResolver calendars,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IEnumerable<IProjectObserver> observers,
        ILogger<ProjectScheduleService> logger)
    {
        _projects = projects;
        _tasks = tasks;
        _scheduler = scheduler;
        _calendars = calendars;
        _locks = locks;
        _session = session;
        _clock = clock;
        _observers = observers;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<ProjectScheduleOutcome> RecalculateAsync(string projectId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectId);

        Project project = null;
        var rescheduled = new List<ProjectTask>();

        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + projectId], _lockTimeout, _lockExpiration, async work =>
        {
            // Fresh copies: a task or the project this session loaded earlier may have been changed by someone else since,
            // and saving that copy would write their change back.
            project = await work.ReadFreshAsync(() => _projects.FindByIdAsync(projectId, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (project is null)
            {
                return new ProjectScheduleOutcome { Error = "not-found" };
            }

            var tasks = await work.ReadFreshListAsync(() => _tasks.ListByProjectAsync(projectId, cancellationToken), ProjectsConstants.CollectionName);
            var calendar = await _calendars.GetAsync(project, cancellationToken);
            var network = Build(project, tasks, calendar);
            var schedule = _scheduler.Schedule(network);

            if (!schedule.Succeeded)
            {
                _logger.LogWarning("The schedule of the project {ProjectId} was refused: {Error} at the task {TaskId}.", projectId.SanitizeLogValue(), schedule.Error.SanitizeLogValue(), schedule.ErrorTaskId.SanitizeLogValue());

                return new ProjectScheduleOutcome { Error = schedule.Error, ErrorTaskId = schedule.ErrorTaskId };
            }

            var changed = 0;

            for (var i = 0; i < tasks.Count; i++)
            {
                var task = tasks[i];
                var result = schedule.Tasks[i];
                var startUtc = CalendarTime.ToUtc(result.StartLocal, calendar.TimeZoneId);
                var finishUtc = CalendarTime.ToUtc(result.FinishLocal, calendar.TimeZoneId);
                var scheduledBefore = task.StartUtc is not null;
                var moved = task.StartUtc != startUtc || task.FinishUtc != finishUtc;

                if (!moved && task.TotalSlackMinutes == result.TotalSlackMinutes && task.Critical == result.Critical && task.PinConflict == result.PinConflict)
                {
                    continue;
                }

                task.StartUtc = startUtc;
                task.FinishUtc = finishUtc;
                task.TotalSlackMinutes = result.TotalSlackMinutes;
                task.Critical = result.Critical;
                task.PinConflict = result.PinConflict;

                await _tasks.UpdateAsync(task, cancellationToken);
                changed++;

                // A task scheduled for the first time isn't rescheduled; only a move of known dates is told.
                if (moved && scheduledBefore)
                {
                    rescheduled.Add(task);
                }
            }

            foreach (var phase in project.Phases ?? [])
            {
                var rollup = schedule.Phases.FirstOrDefault(candidate => string.Equals(candidate.Id, phase.Id, StringComparison.Ordinal));

                phase.StartUtc = rollup?.StartLocal is { } start ? CalendarTime.ToUtc(start, calendar.TimeZoneId) : null;
                phase.FinishUtc = rollup?.FinishLocal is { } finish ? CalendarTime.ToUtc(finish, calendar.TimeZoneId) : null;
                phase.EffortMinutes = rollup?.EffortMinutes ?? 0;
            }

            project.ScheduledStartUtc = tasks.Count == 0 ? null : CalendarTime.ToUtc(schedule.ProjectStartLocal, calendar.TimeZoneId);
            project.ScheduledFinishUtc = tasks.Count == 0 ? null : CalendarTime.ToUtc(schedule.ProjectFinishLocal, calendar.TimeZoneId);
            project.ScheduledUtc = _clock.UtcNow;

            await _projects.UpdateAsync(project, cancellationToken);

            return new ProjectScheduleOutcome
            {
                ChangedTasks = changed,
                PinConflicts = [.. tasks.Where(task => task.PinConflict).Select(task => task.ItemId)],
            };
        }, cancellationToken);

        if (!locked.Locked)
        {
            return new ProjectScheduleOutcome { Error = "locked" };
        }

        foreach (var task in rescheduled)
        {
            foreach (var observer in _observers)
            {
                await observer.OnTaskRescheduledAsync(project, task, cancellationToken);
            }
        }

        return locked.Value;
    }

    /// <inheritdoc/>
    public async Task<ScheduleNetwork> BuildNetworkAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        return Build(project, tasks ?? [], await _calendars.GetAsync(project, cancellationToken));
    }

    // Cancelled tasks take no time but keep their links, so their successors stay where the plan put them.
    private static ScheduleNetwork Build(Project project, IReadOnlyList<ProjectTask> tasks, HoursSchedule calendar)
        => new()
        {
            ProjectStart = project.StartDate,
            Calendar = calendar,
            Phases = [.. (project.Phases ?? []).Select(phase => new SchedulePhase(phase.Id, phase.ParentPhaseId))],
            Tasks = [.. tasks.Select(task => new ScheduleTask
            {
                Id = task.ItemId,
                Minutes = task.Status == ProjectTaskStatus.Cancelled ? 0 : task.DurationMinutes,
                PhaseId = task.PhaseId,
                PinnedStartLocal = task.PinnedStartUtc is { } pinned ? CalendarTime.ToLocal(pinned, calendar.TimeZoneId) : null,
                DependsOn = [.. (task.Dependencies ?? []).Select(dependency => new ScheduleLink(dependency.PredecessorTaskId, dependency.Type, dependency.LagMinutes))],
            })],
        };
}

using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The commands of project tasks. A task of a closed or cancelled project can't be added or changed; dependencies must
/// name tasks of the same project and never go round in a circle; a change that can move dates recalculates the
/// project's schedule.
/// </summary>
public sealed class ProjectTaskService : IProjectTaskService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly ProjectTaskStore _store;
    private readonly ICatalogManager<ProjectTask> _manager;
    private readonly ProjectStore _projects;
    private readonly IProjectScheduleService _schedule;
    private readonly INumberSeries _numbers;
    private readonly ProjectCalendarResolver _calendars;
    private readonly IEnumerable<IProjectCostSource> _costSources;
    private readonly IEnumerable<IProjectUsage> _usages;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<IProjectObserver> _observers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTaskService"/> class.
    /// </summary>
    public ProjectTaskService(
        ProjectTaskStore store,
        ICatalogManager<ProjectTask> manager,
        ProjectStore projects,
        IProjectScheduleService schedule,
        INumberSeries numbers,
        ProjectCalendarResolver calendars,
        IEnumerable<IProjectCostSource> costSources,
        IEnumerable<IProjectUsage> usages,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IEnumerable<IProjectObserver> observers,
        IStringLocalizer<ProjectTaskService> stringLocalizer)
    {
        _store = store;
        _manager = manager;
        _projects = projects;
        _schedule = schedule;
        _numbers = numbers;
        _calendars = calendars;
        _costSources = costSources;
        _usages = usages;
        _locks = locks;
        _session = session;
        _clock = clock;
        _observers = observers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<ProjectTask> FindAsync(string taskId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(taskId) ? null : await _store.FindByIdAsync(taskId, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProjectTask>> ListAsync(string projectId, CancellationToken cancellationToken = default)
        => _store.ListByProjectAsync(projectId, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<ProjectTask>> CreateAsync(ProjectTask task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (await OpenProjectAsync(task.ProjectId, cancellationToken) is not { } project)
        {
            return ProjectResult<ProjectTask>.Failure(S["Tasks can't be added to a closed or cancelled project."]);
        }

        task.ItemId ??= IdGenerator.GenerateId();

        var siblings = await _store.ListByProjectAsync(project.ItemId, cancellationToken);

        if (task.Order <= 0)
        {
            task.Order = siblings.Count == 0 ? 1 : siblings.Max(sibling => sibling.Order) + 1;
        }

        if (string.IsNullOrEmpty(task.Number))
        {
            task.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Task, null, cancellationToken)).Text;
        }

        task.RemainingMinutes = task.RemainingMinutes <= 0 ? task.EstimateMinutes : task.RemainingMinutes;

        if (await CheckAsync(project, task, siblings, cancellationToken) is { Count: > 0 } errors)
        {
            return ProjectResult<ProjectTask>.Failure([.. errors]);
        }

        var validation = await _manager.ValidateAsync(task, cancellationToken);

        if (!validation.Succeeded)
        {
            return ProjectResult<ProjectTask>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
        }

        await _manager.CreateAsync(task, cancellationToken);

        return await RescheduleAsync(task, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<ProjectTask>> UpdateAsync(ProjectTask task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (await OpenProjectAsync(task.ProjectId, cancellationToken) is not { } project)
        {
            return ProjectResult<ProjectTask>.Failure(S["The tasks of a closed or cancelled project can't change."]);
        }

        var siblings = await _store.ListByProjectAsync(project.ItemId, cancellationToken);

        if (await CheckAsync(project, task, siblings, cancellationToken) is { Count: > 0 } errors)
        {
            return ProjectResult<ProjectTask>.Failure([.. errors]);
        }

        var validation = await _manager.ValidateAsync(task, cancellationToken);

        if (!validation.Succeeded)
        {
            return ProjectResult<ProjectTask>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
        }

        await _manager.UpdateAsync(task, null, cancellationToken);

        return await RescheduleAsync(task, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<ProjectTask>> SetStatusAsync(string taskId, ProjectTaskStatus status, string actor, CancellationToken cancellationToken = default)
    {
        if (await _store.FindByIdAsync(taskId, cancellationToken) is not { } found)
        {
            return ProjectResult<ProjectTask>.Failure(S["The task wasn't found."]);
        }

        ProjectTask task = null;
        Project project = null;
        var previous = status;
        var achieved = false;

        // Under the project's lock, on a fresh copy: a schedule recalculation saves tasks under the same lock.
        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + found.ProjectId], _lockTimeout, _lockExpiration, async work =>
        {
            task = await work.ReadFreshAsync(() => _store.FindByIdAsync(taskId, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (task is null)
            {
                return ProjectResult<ProjectTask>.Failure(S["The task wasn't found."]);
            }

            if ((project = await OpenProjectAsync(task.ProjectId, cancellationToken)) is null)
            {
                return ProjectResult<ProjectTask>.Failure(S["The tasks of a closed or cancelled project can't change."]);
            }

            previous = task.Status;

            if (previous == status)
            {
                return ProjectResult<ProjectTask>.Success(task);
            }

            var now = _clock.UtcNow;

            task.Status = status;

            if (status == ProjectTaskStatus.Completed)
            {
                task.CompletedUtc = now;
                task.RemainingWhenCompletedMinutes = task.RemainingMinutes;
                task.RemainingMinutes = 0;

                if (task.IsMilestone && task.AchievedUtc is null)
                {
                    task.AchievedUtc = now;
                    achieved = !task.WasAchievedBefore;
                }
            }
            else
            {
                task.CompletedUtc = null;

                // Not done after all: a milestone isn't achieved any more, and the work that was left is to do again (all of
                // it, for a task completed before what was left was kept).
                if (previous == ProjectTaskStatus.Completed)
                {
                    task.WasAchievedBefore |= task.AchievedUtc is not null;
                    task.AchievedUtc = null;
                    task.RemainingMinutes = task.RemainingMinutes > 0 ? task.RemainingMinutes : task.RemainingWhenCompletedMinutes ?? task.EstimateMinutes;
                    task.RemainingWhenCompletedMinutes = null;
                }
            }

            await _manager.UpdateAsync(task, null, cancellationToken);

            return ProjectResult<ProjectTask>.Success(task);
        }, cancellationToken);

        if (!locked.Locked)
        {
            return ProjectResult<ProjectTask>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        if (!locked.Value.Succeeded || previous == status)
        {
            return locked.Value;
        }

        foreach (var observer in _observers)
        {
            await observer.OnTaskStatusChangedAsync(project, task, previous, cancellationToken);
        }

        // A milestone completed here is achieved too; its observers hear of it once, also when it is reopened and achieved
        // again.
        if (achieved)
        {
            foreach (var observer in _observers)
            {
                await observer.OnMilestoneAchievedAsync(project, task, cancellationToken);
            }
        }

        // A cancelled task takes no time on the schedule, so its successors may move.
        if (status == ProjectTaskStatus.Cancelled || previous == ProjectTaskStatus.Cancelled)
        {
            await _schedule.RecalculateAsync(project.ItemId, cancellationToken);
        }

        return ProjectResult<ProjectTask>.Success(task);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<ProjectTask>> AchieveMilestoneAsync(string taskId, string actor, CancellationToken cancellationToken = default)
    {
        if (await _store.FindByIdAsync(taskId, cancellationToken) is not { } task)
        {
            return ProjectResult<ProjectTask>.Failure(S["The milestone wasn't found."]);
        }

        if (!task.IsMilestone)
        {
            return ProjectResult<ProjectTask>.Failure(S["Only a milestone can be achieved."]);
        }

        if (task.AchievedUtc is not null)
        {
            return ProjectResult<ProjectTask>.Success(task);
        }

        return await SetStatusAsync(taskId, ProjectTaskStatus.Completed, actor, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> DeleteAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (await _store.FindByIdAsync(taskId, cancellationToken) is not { } found)
        {
            return [];
        }

        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + found.ProjectId], _lockTimeout, _lockExpiration, async work =>
        {
            var tasks = await work.ReadFreshListAsync(() => _store.ListByProjectAsync(found.ProjectId, cancellationToken), ProjectsConstants.CollectionName);

            if (tasks.FirstOrDefault(candidate => string.Equals(candidate.ItemId, taskId, StringComparison.Ordinal)) is not { } task)
            {
                return [];
            }

            if (await OpenProjectAsync(task.ProjectId, cancellationToken) is not { } project)
            {
                return [S["The tasks of a closed or cancelled project can't change."].Value];
            }

            // The costs of a task (approved time, parts) count toward the project only while the task exists.
            if (await HasCostsAsync(_costSources, project, task.ItemId, cancellationToken))
            {
                return [S["The task has costs on the project, such as approved time, so it can't be deleted. Cancel it instead."].Value];
            }

            // Records that point to the task would lose it, such as time not approved yet, which then has no project to be
            // billed as.
            if (await FindUsageAsync(_usages, new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId), cancellationToken) is { } usage)
            {
                return [S["The task is in use and can't be deleted: {0} Cancel it instead.", usage].Value];
            }

            // The tasks that depend on it lose that dependency.
            foreach (var successor in tasks)
            {
                if (successor.ItemId != task.ItemId
                    && successor.Dependencies?.RemoveAll(dependency => string.Equals(dependency.PredecessorTaskId, task.ItemId, StringComparison.Ordinal)) > 0)
                {
                    await _store.UpdateAsync(successor, cancellationToken);
                }
            }

            await _manager.DeleteAsync(task, cancellationToken);

            return (IReadOnlyList<string>)[];
        }, cancellationToken);

        if (!locked.Locked)
        {
            return [S["The project is being changed by someone else. Try again."]];
        }

        if (locked.Value.Count == 0)
        {
            await _schedule.RecalculateAsync(found.ProjectId, cancellationToken);
        }

        return locked.Value;
    }

    // Whether a cost source counts a cost of the task, such as its approved time.
    internal static async Task<bool> HasCostsAsync(IEnumerable<IProjectCostSource> sources, Project project, string taskId, CancellationToken cancellationToken)
    {
        foreach (var source in sources)
        {
            if ((await source.GetCostsAsync(project, [taskId], cancellationToken))?.Any(cost => string.Equals(cost.TaskId, taskId, StringComparison.Ordinal)) == true)
            {
                return true;
            }
        }

        return false;
    }

    // Why another module's records point to a project or a task, or null when none do.
    internal static async Task<string> FindUsageAsync(IEnumerable<IProjectUsage> usages, RecordRef record, CancellationToken cancellationToken)
    {
        foreach (var usage in usages)
        {
            if (await usage.GetUsageAsync(record, cancellationToken) is { Length: > 0 } reason)
            {
                return reason;
            }
        }

        return null;
    }

    private async Task<ProjectResult<ProjectTask>> RescheduleAsync(ProjectTask task, CancellationToken cancellationToken)
    {
        // Committed under the project's lock, so a recalculation that is running can't save its copy of the task over
        // this change.
        var committed = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + task.ProjectId], _lockTimeout, _lockExpiration, _ => Task.FromResult(true), cancellationToken);

        if (!committed.Locked)
        {
            _session.Detach(task, ProjectsConstants.CollectionName);

            return ProjectResult<ProjectTask>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        var outcome = await _schedule.RecalculateAsync(task.ProjectId, cancellationToken);

        // The recalculation saved the tasks it changed; read the task again for its dates.
        var saved = await _store.FindByIdAsync(task.ItemId, cancellationToken) ?? task;

        return ProjectResult<ProjectTask>.Success(saved, saved.PinConflict ? [S["The task is pinned earlier than its predecessors allow."].Value] : outcome.Succeeded ? [] : [await DescribeAsync(outcome, cancellationToken)]);
    }

    // Why the schedule couldn't be worked out, in words, naming the task when there is one.
    private async Task<string> DescribeAsync(ProjectScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        var title = string.IsNullOrEmpty(outcome.ErrorTaskId) ? null : (await _store.FindByIdAsync(outcome.ErrorTaskId, cancellationToken))?.Title;

        return outcome.Error switch
        {
            ProjectsConstants.ScheduleErrors.PinBeforeProjectStart => S["The schedule can't be worked out: the task {0} is pinned before the project starts. Move its pin or the project's start.", title ?? outcome.ErrorTaskId].Value,
            ProjectsConstants.ScheduleErrors.Cycle => S["The schedule can't be worked out: the dependencies go round in a circle at the task {0}.", title ?? outcome.ErrorTaskId].Value,
            "locked" => S["The schedule wasn't worked out again because the project is being changed by someone else. Try again."].Value,
            _ => S["The schedule can't be worked out: {0}.", outcome.Error].Value,
        };
    }

    private async Task<Project> OpenProjectAsync(string projectId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(projectId) && await _projects.FindByIdAsync(projectId, cancellationToken) is { } project && ProjectLifecycle.IsOpen(project.Status)
            ? project
            : null;

    // Dependencies name tasks of the same project and never go round in a circle; the phase is one of the project's; a
    // pin is on or after the project's start, since the scheduler refuses the whole project otherwise.
    private async Task<List<string>> CheckAsync(Project project, ProjectTask task, IReadOnlyList<ProjectTask> siblings, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (task.PinnedStartUtc is { } pinned
            && DateOnly.FromDateTime(CalendarTime.ToLocal(pinned, (await _calendars.GetAsync(project, cancellationToken)).TimeZoneId)) < project.StartDate)
        {
            errors.Add(S["The task can't be pinned before the project starts on {0}.", project.StartDate.ToString("d", CultureInfo.CurrentCulture)]);
        }
        var ids = siblings.Select(sibling => sibling.ItemId).ToHashSet(StringComparer.Ordinal);

        if (!string.IsNullOrEmpty(task.PhaseId) && !(project.Phases ?? []).Any(phase => string.Equals(phase.Id, task.PhaseId, StringComparison.Ordinal)))
        {
            errors.Add(S["The task sits in a phase the project doesn't have."]);
        }

        if ((task.Dependencies ?? []).Any(dependency => !ids.Contains(dependency.PredecessorTaskId ?? string.Empty) || dependency.PredecessorTaskId == task.ItemId))
        {
            errors.Add(S["A dependency names a task the project doesn't have."]);
        }

        var network = siblings.Where(sibling => sibling.ItemId != task.ItemId)
            .Select(sibling => (sibling.ItemId, (IEnumerable<string>)(sibling.Dependencies ?? []).Select(dependency => dependency.PredecessorTaskId)))
            .Append((task.ItemId, (task.Dependencies ?? []).Select(dependency => dependency.PredecessorTaskId)));

        if (ProjectNetworks.HasCycle(network))
        {
            errors.Add(S["The dependencies would go round in a circle."]);
        }

        return errors;
    }
}

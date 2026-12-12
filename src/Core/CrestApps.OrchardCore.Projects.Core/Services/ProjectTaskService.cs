using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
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
    private readonly ProjectTaskStore _store;
    private readonly ICatalogManager<ProjectTask> _manager;
    private readonly ProjectStore _projects;
    private readonly IProjectScheduleService _schedule;
    private readonly INumberSeries _numbers;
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

        if (Check(project, task, siblings) is { Count: > 0 } errors)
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

        if (Check(project, task, siblings) is { Count: > 0 } errors)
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
        if (await _store.FindByIdAsync(taskId, cancellationToken) is not { } task)
        {
            return ProjectResult<ProjectTask>.Failure(S["The task wasn't found."]);
        }

        if (await OpenProjectAsync(task.ProjectId, cancellationToken) is not { } project)
        {
            return ProjectResult<ProjectTask>.Failure(S["The tasks of a closed or cancelled project can't change."]);
        }

        var previous = task.Status;

        if (previous == status)
        {
            return ProjectResult<ProjectTask>.Success(task);
        }

        var now = _clock.UtcNow;
        var achieved = false;

        task.Status = status;

        if (status == ProjectTaskStatus.Completed)
        {
            task.CompletedUtc = now;
            task.RemainingMinutes = 0;

            if (task.IsMilestone && task.AchievedUtc is null)
            {
                task.AchievedUtc = now;
                achieved = true;
            }
        }
        else
        {
            task.CompletedUtc = null;
        }

        await _manager.UpdateAsync(task, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnTaskStatusChangedAsync(project, task, previous, cancellationToken);
        }

        // A milestone completed here is achieved too; its observers hear of it once.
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
        if (await _store.FindByIdAsync(taskId, cancellationToken) is not { } task)
        {
            return [];
        }

        if (await OpenProjectAsync(task.ProjectId, cancellationToken) is null)
        {
            return [S["The tasks of a closed or cancelled project can't change."]];
        }

        // The tasks that depend on it lose that dependency.
        foreach (var successor in await _store.ListByProjectAsync(task.ProjectId, cancellationToken))
        {
            if (successor.ItemId != task.ItemId
                && successor.Dependencies?.RemoveAll(dependency => string.Equals(dependency.PredecessorTaskId, task.ItemId, StringComparison.Ordinal)) > 0)
            {
                await _store.UpdateAsync(successor, cancellationToken);
            }
        }

        await _manager.DeleteAsync(task, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
        await _schedule.RecalculateAsync(task.ProjectId, cancellationToken);

        return [];
    }

    private async Task<ProjectResult<ProjectTask>> RescheduleAsync(ProjectTask task, CancellationToken cancellationToken)
    {
        await _session.SaveChangesAsync(cancellationToken);

        var outcome = await _schedule.RecalculateAsync(task.ProjectId, cancellationToken);

        // The recalculation saved the tasks it changed; read the task again for its dates.
        var saved = await _store.FindByIdAsync(task.ItemId, cancellationToken) ?? task;

        return ProjectResult<ProjectTask>.Success(saved, saved.PinConflict ? [S["The task is pinned earlier than its predecessors allow."].Value] : outcome.Succeeded ? [] : [outcome.Error]);
    }

    private async Task<Project> OpenProjectAsync(string projectId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(projectId) && await _projects.FindByIdAsync(projectId, cancellationToken) is { } project && ProjectLifecycle.IsOpen(project.Status)
            ? project
            : null;

    // Dependencies name tasks of the same project and never go round in a circle; the phase is one of the project's.
    private List<string> Check(Project project, ProjectTask task, IReadOnlyList<ProjectTask> siblings)
    {
        var errors = new List<string>();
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

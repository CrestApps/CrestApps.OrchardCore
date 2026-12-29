using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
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
/// The commands of a project. Status changes follow the life cycle (Planning → Active ⇄ OnHold → Completed → Closed;
/// Cancelled from Planning, Active or OnHold), closing checks its blockers, and each command runs under the project's
/// lock and saves in one session before observers hear of it.
/// </summary>
public sealed class ProjectService : IProjectService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly ProjectStore _store;
    private readonly ICatalogManager<Project> _manager;
    private readonly ProjectTaskStore _tasks;
    private readonly ICatalogManager<ProjectTask> _taskManager;
    private readonly ChangeOrderStore _changeOrders;
    private readonly ICatalogManager<ChangeOrder> _changeOrderManager;
    private readonly IEnumerable<IProjectCostSource> _costSources;
    private readonly IEnumerable<IProjectUsage> _usages;
    private readonly INumberSeries _numbers;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<IProjectCloseCheck> _closeChecks;
    private readonly IEnumerable<IProjectObserver> _observers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectService"/> class.
    /// </summary>
    public ProjectService(
        ProjectStore store,
        ICatalogManager<Project> manager,
        ProjectTaskStore tasks,
        ICatalogManager<ProjectTask> taskManager,
        ChangeOrderStore changeOrders,
        ICatalogManager<ChangeOrder> changeOrderManager,
        IEnumerable<IProjectCostSource> costSources,
        IEnumerable<IProjectUsage> usages,
        INumberSeries numbers,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IEnumerable<IProjectCloseCheck> closeChecks,
        IEnumerable<IProjectObserver> observers,
        IStringLocalizer<ProjectService> stringLocalizer)
    {
        _store = store;
        _manager = manager;
        _tasks = tasks;
        _taskManager = taskManager;
        _changeOrders = changeOrders;
        _changeOrderManager = changeOrderManager;
        _costSources = costSources;
        _usages = usages;
        _numbers = numbers;
        _locks = locks;
        _session = session;
        _clock = clock;
        _closeChecks = closeChecks;
        _observers = observers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<Project> FindAsync(string projectId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(projectId) ? null : await _store.FindByIdAsync(projectId, cancellationToken);

    /// <inheritdoc/>
    public Task<(IReadOnlyList<Project> Projects, int Count)> ListAsync(ProjectScope scope, ProjectListQuery query, CancellationToken cancellationToken = default)
    {
        if (scope is null)
        {
            return Task.FromResult<(IReadOnlyList<Project>, int)>(([], 0));
        }

        return _store.ListAsync(scope, query ?? new ProjectListQuery(), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> CreateAsync(Project project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        project.ItemId ??= IdGenerator.GenerateId();
        project.Status = ProjectStatus.Planning;

        if (string.IsNullOrEmpty(project.Number))
        {
            project.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Project, null, cancellationToken)).Text;
        }

        var validation = await _manager.ValidateAsync(project, cancellationToken);

        if (!validation.Succeeded)
        {
            return ProjectResult<Project>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
        }

        await _manager.CreateAsync(project, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnCreatedAsync(project, cancellationToken);
        }

        return ProjectResult<Project>.Success(project);
    }

    /// <inheritdoc/>
    public Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, CancellationToken cancellationToken = default)
        => UpdateAsync(projectId, change, status: null, closeOverrideReason: null, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, ProjectStatus? status, string closeOverrideReason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var previous = default(ProjectStatus);

        var (result, changed, returned) = await ChangeAsync(projectId, async project =>
        {
            previous = project.Status;

            await change(project);

            // The status moves only through its life cycle.
            project.Status = previous;

            var validation = await _manager.ValidateAsync(project, cancellationToken);
            var refused = validation.Succeeded
                ? await MoveAsync(project, status ?? previous, closeOverrideReason, cancellationToken)
                : ProjectResult<Project>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);

            if (refused is not null)
            {
                // The refused copy leaves the session, so nothing later in the request reads or saves it.
                _session.Detach(project, ProjectsConstants.CollectionName);

                return (refused, false);
            }

            await _manager.UpdateAsync(project, null, cancellationToken);

            return (ProjectResult<Project>.Success(project), true);
        }, cancellationToken);

        if (changed)
        {
            await TellMovedAsync(result.Value, previous, returned, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<ProjectResult<Project>> ChangeStatusAsync(string projectId, ProjectStatus status, string actor, CancellationToken cancellationToken = default)
        => SaveStatusAsync(projectId, status, overrideReason: null, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProjectCloseBlocker>> GetCloseBlockersAsync(string projectId, CancellationToken cancellationToken = default)
    {
        if (await _store.FindByIdAsync(projectId, cancellationToken) is not { } project)
        {
            return [];
        }

        return await BlockersAsync(project, await _tasks.ListByProjectAsync(projectId, cancellationToken), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ProjectResult<Project>> CloseAsync(string projectId, string overrideReason, string actor, CancellationToken cancellationToken = default)
        => SaveStatusAsync(projectId, ProjectStatus.Closed, overrideReason, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> CaptureBaselineAsync(string projectId, string name, string actor, CancellationToken cancellationToken = default)
    {
        ProjectBaseline baseline = null;

        var (result, changed, _) = await ChangeAsync(projectId, async project =>
        {
            project.Baselines ??= [];

            if (project.Baselines.Count >= ProjectsConstants.MaxBaselines)
            {
                return (ProjectResult<Project>.Failure(S["A project keeps at most {0} baselines. Remove one first.", ProjectsConstants.MaxBaselines]), false);
            }

            var tasks = await _tasks.ListByProjectAsync(projectId, cancellationToken);
            baseline = new ProjectBaseline
            {
                Id = IdGenerator.GenerateId(),
                Name = string.IsNullOrWhiteSpace(name) ? S["Baseline {0}", project.Baselines.Count + 1].Value : name.Trim(),
                CapturedUtc = _clock.UtcNow,
                CapturedBy = actor,
                BudgetHours = (project.BudgetLines ?? []).Sum(line => line.Hours),
                BudgetAmount = (project.BudgetLines ?? []).Sum(line => line.Amount),
                FinishUtc = project.ScheduledFinishUtc,
                Tasks = [.. tasks.Select(task => new ProjectBaselineTask
                {
                    TaskId = task.ItemId,
                    StartUtc = task.StartUtc,
                    FinishUtc = task.FinishUtc,
                    EstimateMinutes = task.EstimateMinutes,
                })],
            };

            project.Baselines.Add(baseline);
            await _manager.UpdateAsync(project, null, cancellationToken);

            return (ProjectResult<Project>.Success(project), true);
        }, cancellationToken);

        if (changed)
        {
            foreach (var observer in _observers)
            {
                await observer.OnBaselineCapturedAsync(result.Value, baseline, cancellationToken);
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> DeleteAsync(string projectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(projectId))
        {
            return [];
        }

        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + projectId], _lockTimeout, _lockExpiration, async work =>
        {
            if (await work.ReadFreshAsync(() => _store.FindByIdAsync(projectId, cancellationToken).AsTask(), ProjectsConstants.CollectionName) is not { } project)
            {
                return [];
            }

            if (project.Status is not (ProjectStatus.Planning or ProjectStatus.Cancelled))
            {
                return [S["Only a project still in planning, or cancelled, can be deleted."].Value];
            }

            if (await ProjectTaskService.FindUsageAsync(_usages, new RecordRef(ProjectsConstants.RecordKinds.Project, projectId), cancellationToken) is { } projectUsage)
            {
                return [S["The project is in use and can't be deleted: {0}", projectUsage].Value];
            }

            var tasks = await work.ReadFreshListAsync(() => _tasks.ListByProjectAsync(projectId, cancellationToken), ProjectsConstants.CollectionName);

            foreach (var task in tasks)
            {
                if (await ProjectTaskService.HasCostsAsync(_costSources, project, task.ItemId, cancellationToken))
                {
                    return [S["The task {0} has costs on the project, such as approved time, so the project can't be deleted.", task.Title].Value];
                }

                if (await ProjectTaskService.FindUsageAsync(_usages, new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId), cancellationToken) is { } usage)
                {
                    return [S["The task {0} is in use, so the project can't be deleted: {1}", task.Title, usage].Value];
                }
            }

            // The tasks and change orders go with the project; a cancelled project's tasks can't be deleted one by one.
            foreach (var task in tasks)
            {
                await _taskManager.DeleteAsync(task, cancellationToken);
            }

            foreach (var changeOrder in await _changeOrders.ListByProjectAsync(projectId, cancellationToken))
            {
                await _changeOrderManager.DeleteAsync(changeOrder, cancellationToken);
            }

            await _manager.DeleteAsync(project, cancellationToken);

            return (IReadOnlyList<string>)[];
        }, cancellationToken);

        return locked.Locked ? locked.Value : [S["The project is being changed by someone else. Try again."].Value];
    }

    // Runs a change of one project under its lock, on a copy read fresh from the database, and commits it before the
    // lock is released; observers are told by the caller, after the commit, also of the change orders the end of the
    // project returned to draft.
    private async Task<(ProjectResult<Project> Result, bool Changed, IReadOnlyList<ChangeOrder> Returned)> ChangeAsync(string projectId, Func<Project, Task<(ProjectResult<Project> Result, bool Changed)>> change, CancellationToken cancellationToken)
    {
        var locked = await _session.ChangeLockedAsync<(ProjectResult<Project>, bool, IReadOnlyList<ChangeOrder>)>(_locks, [ProjectsConstants.LockPrefix + projectId], _lockTimeout, _lockExpiration, async work =>
        {
            if (await work.ReadFreshAsync(() => _store.FindByIdAsync(projectId, cancellationToken).AsTask(), ProjectsConstants.CollectionName) is not { } project)
            {
                return (ProjectResult<Project>.Failure(S["The project wasn't found."]), false, []);
            }

            var wasOpen = ProjectLifecycle.IsOpen(project.Status);
            var (result, changed) = await change(project);
            var ended = changed && wasOpen && !ProjectLifecycle.IsOpen(project.Status);

            return (result, changed, ended ? await ReturnChangeOrdersAsync(work, projectId, cancellationToken) : []);
        }, cancellationToken);

        return locked.Locked ? locked.Value : (ProjectResult<Project>.Failure(S["The project is being changed by someone else. Try again."]), false, []);
    }

    // The change orders of a closed or cancelled project can't move, so those that wait for a decision go back to draft in
    // the commit that ends it: nobody is left deciding something that can't be applied.
    private async Task<IReadOnlyList<ChangeOrder>> ReturnChangeOrdersAsync(LockedChange work, string projectId, CancellationToken cancellationToken)
    {
        var changeOrders = await work.ReadFreshListAsync(() => _changeOrders.ListByProjectAsync(projectId, cancellationToken), ProjectsConstants.CollectionName);
        var waiting = changeOrders.Where(changeOrder => changeOrder.Status == ChangeOrderStatus.Submitted).ToList();

        foreach (var changeOrder in waiting)
        {
            changeOrder.ReturnToDraft();
            await _changeOrderManager.UpdateAsync(changeOrder, null, cancellationToken);
        }

        return waiting;
    }

    // Moves a project to a status and saves it alone.
    private async Task<ProjectResult<Project>> SaveStatusAsync(string projectId, ProjectStatus status, string overrideReason, CancellationToken cancellationToken)
    {
        var previous = status;

        var (result, changed, returned) = await ChangeAsync(projectId, async project =>
        {
            previous = project.Status;

            if (await MoveAsync(project, status, overrideReason, cancellationToken) is { } refused)
            {
                return (refused, false);
            }

            if (previous == status)
            {
                return (ProjectResult<Project>.Success(project), false);
            }

            await _manager.UpdateAsync(project, null, cancellationToken);

            return (ProjectResult<Project>.Success(project), true);
        }, cancellationToken);

        if (changed)
        {
            await TellMovedAsync(result.Value, previous, returned, cancellationToken);
        }

        return result;
    }

    // Moves the fresh copy of a project to a status, for the caller to save; gives why it can't go there, or null.
    private async Task<ProjectResult<Project>> MoveAsync(Project project, ProjectStatus status, string overrideReason, CancellationToken cancellationToken)
    {
        if (project.Status == status)
        {
            return null;
        }

        if (!ProjectLifecycle.CanMove(project.Status, status))
        {
            return Refused(status == ProjectStatus.Closed
                ? S["Only a completed project can be closed."]
                : S["A project can't go from {0} to {1}.", project.Status, status]);
        }

        if (status == ProjectStatus.Closed)
        {
            var blockers = await BlockersAsync(project, await _tasks.ListByProjectAsync(project.ItemId, cancellationToken), cancellationToken);
            var reason = string.IsNullOrWhiteSpace(overrideReason) ? null : overrideReason.Trim();

            if (blockers.Count > 0 && reason is null)
            {
                return Refused([.. blockers.Select(blocker => blocker.Message)]);
            }

            project.ClosedUtc = _clock.UtcNow;
            project.CloseOverrideReason = blockers.Count > 0 ? reason : null;
            project.OverriddenBlockers = [.. blockers.Select(blocker => blocker.Code)];
        }

        project.Status = status;

        return null;

        static ProjectResult<Project> Refused(params string[] errors)
            => new() { Errors = errors, Field = nameof(Project.Status) };
    }

    // Tells the observers of a project whose status changed, and of the change orders its end returned to draft, once it
    // is committed.
    private async Task TellMovedAsync(Project project, ProjectStatus previous, IReadOnlyList<ChangeOrder> returned, CancellationToken cancellationToken)
    {
        if (project.Status == previous)
        {
            return;
        }

        foreach (var observer in _observers)
        {
            await observer.OnStatusChangedAsync(project, previous, cancellationToken);

            if (project.Status == ProjectStatus.Closed)
            {
                await observer.OnClosedAsync(project, cancellationToken);
            }

            foreach (var changeOrder in returned)
            {
                await observer.OnChangeOrderChangedAsync(project, changeOrder, cancellationToken);
            }
        }
    }

    private async Task<IReadOnlyList<ProjectCloseBlocker>> BlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken)
    {
        var blockers = new List<ProjectCloseBlocker>();
        var open = tasks.Count(task => task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled));

        if (open > 0)
        {
            blockers.Add(new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.OpenTasks, S["{0} tasks are neither completed nor cancelled.", open], open));
        }

        foreach (var check in _closeChecks)
        {
            blockers.AddRange(await check.GetBlockersAsync(project, tasks, cancellationToken));
        }

        return blockers;
    }
}

/// <summary>
/// The life cycle of a project.
/// </summary>
public static class ProjectLifecycle
{
    /// <summary>
    /// Gets whether a project may go from one status to another.
    /// </summary>
    /// <param name="from">The status now.</param>
    /// <param name="to">The status wanted.</param>
    /// <returns>Whether it may.</returns>
    public static bool CanMove(ProjectStatus from, ProjectStatus to)
        => (from, to) switch
        {
            (ProjectStatus.Planning, ProjectStatus.Active) => true,
            (ProjectStatus.Active, ProjectStatus.OnHold) => true,
            (ProjectStatus.OnHold, ProjectStatus.Active) => true,
            (ProjectStatus.Active, ProjectStatus.Completed) => true,
            (ProjectStatus.Completed, ProjectStatus.Active) => true,
            (ProjectStatus.Completed, ProjectStatus.Closed) => true,
            (ProjectStatus.Planning or ProjectStatus.Active or ProjectStatus.OnHold, ProjectStatus.Cancelled) => true,
            _ => false,
        };

    /// <summary>
    /// Gets whether the tasks of a project in a status may still change.
    /// </summary>
    /// <param name="status">The project's status.</param>
    /// <returns>Whether they may.</returns>
    public static bool IsOpen(ProjectStatus status)
        => status is not (ProjectStatus.Closed or ProjectStatus.Cancelled);

    /// <summary>
    /// Gets the statuses a project may move to from one, closing included.
    /// </summary>
    /// <param name="from">The status now.</param>
    /// <returns>The statuses.</returns>
    public static IReadOnlyList<ProjectStatus> Next(ProjectStatus from)
        => [.. Enum.GetValues<ProjectStatus>().Where(to => CanMove(from, to))];
}

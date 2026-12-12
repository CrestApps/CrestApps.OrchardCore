using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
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
    public async Task<ProjectResult<Project>> ChangeStatusAsync(string projectId, ProjectStatus status, string actor, CancellationToken cancellationToken = default)
    {
        if (status == ProjectStatus.Closed)
        {
            return await CloseAsync(projectId, null, actor, cancellationToken);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(ProjectsConstants.LockPrefix + projectId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return ProjectResult<Project>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        await using (locker)
        {
            if (await _store.FindByIdAsync(projectId, cancellationToken) is not { } project)
            {
                return ProjectResult<Project>.Failure(S["The project wasn't found."]);
            }

            var previous = project.Status;

            if (previous == status)
            {
                return ProjectResult<Project>.Success(project);
            }

            if (!ProjectLifecycle.CanMove(previous, status))
            {
                return ProjectResult<Project>.Failure(S["A project can't go from {0} to {1}.", previous, status]);
            }

            project.Status = status;
            await _manager.UpdateAsync(project, null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var observer in _observers)
            {
                await observer.OnStatusChangedAsync(project, previous, cancellationToken);
            }

            return ProjectResult<Project>.Success(project);
        }
    }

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
    public async Task<ProjectResult<Project>> CloseAsync(string projectId, string overrideReason, string actor, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(ProjectsConstants.LockPrefix + projectId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return ProjectResult<Project>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        await using (locker)
        {
            if (await _store.FindByIdAsync(projectId, cancellationToken) is not { } project)
            {
                return ProjectResult<Project>.Failure(S["The project wasn't found."]);
            }

            if (project.Status == ProjectStatus.Closed)
            {
                return ProjectResult<Project>.Success(project);
            }

            if (!ProjectLifecycle.CanMove(project.Status, ProjectStatus.Closed))
            {
                return ProjectResult<Project>.Failure(S["Only a completed project can be closed."]);
            }

            var blockers = await BlockersAsync(project, await _tasks.ListByProjectAsync(projectId, cancellationToken), cancellationToken);
            var reason = string.IsNullOrWhiteSpace(overrideReason) ? null : overrideReason.Trim();

            if (blockers.Count > 0 && reason is null)
            {
                return ProjectResult<Project>.Failure([.. blockers.Select(blocker => blocker.Message)]);
            }

            var previous = project.Status;

            project.Status = ProjectStatus.Closed;
            project.ClosedUtc = _clock.UtcNow;
            project.CloseOverrideReason = blockers.Count > 0 ? reason : null;
            project.OverriddenBlockers = [.. blockers.Select(blocker => blocker.Code)];

            await _manager.UpdateAsync(project, null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var observer in _observers)
            {
                await observer.OnStatusChangedAsync(project, previous, cancellationToken);
                await observer.OnClosedAsync(project, cancellationToken);
            }

            return ProjectResult<Project>.Success(project);
        }
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> CaptureBaselineAsync(string projectId, string name, string actor, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(ProjectsConstants.LockPrefix + projectId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return ProjectResult<Project>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        await using (locker)
        {
            if (await _store.FindByIdAsync(projectId, cancellationToken) is not { } project)
            {
                return ProjectResult<Project>.Failure(S["The project wasn't found."]);
            }

            project.Baselines ??= [];

            if (project.Baselines.Count >= ProjectsConstants.MaxBaselines)
            {
                return ProjectResult<Project>.Failure(S["A project keeps at most {0} baselines. Remove one first.", ProjectsConstants.MaxBaselines]);
            }

            var tasks = await _tasks.ListByProjectAsync(projectId, cancellationToken);
            var baseline = new ProjectBaseline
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
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var observer in _observers)
            {
                await observer.OnBaselineCapturedAsync(project, baseline, cancellationToken);
            }

            return ProjectResult<Project>.Success(project);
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

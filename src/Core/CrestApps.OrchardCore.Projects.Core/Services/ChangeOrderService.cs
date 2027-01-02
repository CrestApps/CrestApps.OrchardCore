using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The life cycle of change orders: a draft is submitted (Approvals asks its approvers when it is on), then approved or
/// rejected; an approved change order adds its budget line to the project once, under the project's lock, and is then
/// applied. A change order of a closed or cancelled project can't move, and one something else decides first, such as a
/// pending approval request (<see cref="IChangeOrderDecisionCheck"/>), can't be approved or rejected here. Nobody decides
/// a change order they wrote, submitted or last changed the figures of.
/// </summary>
public sealed class ChangeOrderService : IChangeOrderService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly ChangeOrderStore _store;
    private readonly ICatalogManager<ChangeOrder> _manager;
    private readonly ProjectStore _projects;
    private readonly ICatalogManager<Project> _projectManager;
    private readonly INumberSeries _numbers;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<IProjectObserver> _observers;
    private readonly IEnumerable<IChangeOrderDecisionCheck> _decisionChecks;
    private readonly IEnumerable<IChangeOrderSubmitCheck> _submitChecks;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrderService"/> class.
    /// </summary>
    public ChangeOrderService(
        ChangeOrderStore store,
        ICatalogManager<ChangeOrder> manager,
        ProjectStore projects,
        ICatalogManager<Project> projectManager,
        INumberSeries numbers,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IEnumerable<IProjectObserver> observers,
        IEnumerable<IChangeOrderDecisionCheck> decisionChecks,
        IEnumerable<IChangeOrderSubmitCheck> submitChecks,
        IStringLocalizer<ChangeOrderService> stringLocalizer)
    {
        _store = store;
        _manager = manager;
        _projects = projects;
        _projectManager = projectManager;
        _numbers = numbers;
        _locks = locks;
        _session = session;
        _clock = clock;
        _observers = observers;
        _decisionChecks = decisionChecks;
        _submitChecks = submitChecks;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ChangeOrder>> ListAsync(string projectId, CancellationToken cancellationToken = default)
        => _store.ListByProjectAsync(projectId, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<ChangeOrder>> CreateAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        if (await _projects.FindByIdAsync(changeOrder.ProjectId, cancellationToken) is not { } project || !ProjectLifecycle.IsOpen(project.Status))
        {
            return ProjectResult<ChangeOrder>.Failure(S["Change orders can't be added to a closed or cancelled project."]);
        }

        changeOrder.ItemId ??= IdGenerator.GenerateId();
        changeOrder.Status = ChangeOrderStatus.Draft;

        if (string.IsNullOrEmpty(changeOrder.Number))
        {
            changeOrder.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.ChangeOrder, null, cancellationToken)).Text;
        }

        var validation = await _manager.ValidateAsync(changeOrder, cancellationToken);

        if (!validation.Succeeded)
        {
            return ProjectResult<ChangeOrder>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
        }

        await _manager.CreateAsync(changeOrder, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return ProjectResult<ChangeOrder>.Success(changeOrder);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<ChangeOrder>> SubmitAsync(string changeOrderId, ClaimsPrincipal requester, CancellationToken cancellationToken = default)
        => await MoveAsync(changeOrderId, ChangeOrderStatus.Draft, async (project, changeOrder) =>
        {
            foreach (var check in _submitChecks)
            {
                if (await check.GetBlockerAsync(project, changeOrder, requester, cancellationToken) is { Length: > 0 } blocker)
                {
                    return blocker;
                }
            }

            changeOrder.Status = ChangeOrderStatus.Submitted;
            changeOrder.SubmittedUtc = _clock.UtcNow;
            changeOrder.SubmittedByUserId = requester?.FindFirstValue(ClaimTypes.NameIdentifier);

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<string> GetDecisionBlockerAsync(ChangeOrder changeOrder, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        if (await _projects.FindByIdAsync(changeOrder.ProjectId, cancellationToken) is not { } project || !ProjectLifecycle.IsOpen(project.Status))
        {
            return S["The change orders of a closed or cancelled project can't move."];
        }

        return await FindHoldAsync(changeOrder, cancellationToken) ?? FindOwnBlocker(changeOrder, userId);
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<ChangeOrder>> WithdrawAsync(string changeOrderId, CancellationToken cancellationToken = default)
        => await MoveAsync(changeOrderId, ChangeOrderStatus.Submitted, (project, changeOrder) =>
        {
            changeOrder.ReturnToDraft();

            return Task.FromResult<string>(null);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<ChangeOrder>> ApproveAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default)
        => await MoveAsync(changeOrderId, ChangeOrderStatus.Submitted, async (project, changeOrder) =>
        {
            if (FindOwnBlocker(changeOrder, userId) is { } blocker)
            {
                return blocker;
            }

            var now = _clock.UtcNow;

            changeOrder.Status = ChangeOrderStatus.Approved;
            changeOrder.DecidedUtc = now;
            changeOrder.DecidedBy = actor;
            changeOrder.DecisionNote = note;

            // Applied once: the line carries the change order's id, so a second approval finds it and adds nothing.
            project.BudgetLines ??= [];

            if (!project.BudgetLines.Any(line => string.Equals(line.ChangeOrderId, changeOrder.ItemId, StringComparison.Ordinal)))
            {
                project.BudgetLines.Add(new ProjectBudgetLine
                {
                    Id = IdGenerator.GenerateId(),
                    PhaseId = changeOrder.PhaseId,
                    Category = changeOrder.Category,
                    Description = $"{changeOrder.Number} {changeOrder.Title}".Trim(),
                    Hours = Math.Round(changeOrder.EffortDeltaMinutes / 60m, 2, MidpointRounding.AwayFromZero),
                    Amount = changeOrder.AmountDelta,
                    ChangeOrderId = changeOrder.ItemId,
                });

                // The new budget is the base of the thresholds again.
                project.ThresholdsReached?.Clear();
                await _projectManager.UpdateAsync(project, null, cancellationToken);
            }

            changeOrder.Status = ChangeOrderStatus.Applied;
            changeOrder.AppliedUtc = now;

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<ProjectResult<ChangeOrder>> RejectAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default)
        => await MoveAsync(changeOrderId, ChangeOrderStatus.Submitted, (project, changeOrder) =>
        {
            if (FindOwnBlocker(changeOrder, userId) is { } blocker)
            {
                return Task.FromResult(blocker);
            }

            changeOrder.Status = ChangeOrderStatus.Rejected;
            changeOrder.DecidedUtc = _clock.UtcNow;
            changeOrder.DecidedBy = actor;
            changeOrder.DecisionNote = note;

            return Task.FromResult<string>(null);
        }, cancellationToken);

    // Nobody decides their own figures.
    private string FindOwnBlocker(ChangeOrder changeOrder, string userId)
        => !string.IsNullOrEmpty(userId) && changeOrder.GetOwnUserIds().Contains(userId, StringComparer.Ordinal)
            ? S["You wrote, changed or submitted this change order, so someone else decides it."].Value
            : null;

    // What decides the change order before anyone here may.
    private async Task<string> FindHoldAsync(ChangeOrder changeOrder, CancellationToken cancellationToken)
    {
        foreach (var check in _decisionChecks)
        {
            if (await check.GetBlockerAsync(changeOrder, cancellationToken) is { Length: > 0 } hold)
            {
                return hold;
            }
        }

        return null;
    }

    // Each move runs under the project's lock, reads the change order and its project again from the database (the
    // session may track copies loaded before the lock), and commits both before the lock is released. A move that gives a
    // reason was refused and has changed nothing.
    private async Task<ProjectResult<ChangeOrder>> MoveAsync(string changeOrderId, ChangeOrderStatus from, Func<Project, ChangeOrder, Task<string>> move, CancellationToken cancellationToken)
    {
        if (await _store.FindByIdAsync(changeOrderId, cancellationToken) is not { } found)
        {
            return ProjectResult<ChangeOrder>.Failure(S["The change order wasn't found."]);
        }

        Project project = null;
        var moved = false;

        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + found.ProjectId], _lockTimeout, _lockExpiration, async work =>
        {
            // Only a submitted change order is decided; every way to decide or withdraw one comes through here. Asked
            // before the change order is read: a request withdrawn in between returns it to draft in the same commit, so
            // the fresh copy below is then no longer submitted and the decision is refused.
            if (from == ChangeOrderStatus.Submitted && await FindHoldAsync(found, cancellationToken) is { } hold)
            {
                return ProjectResult<ChangeOrder>.Failure(hold);
            }

            var changeOrder = await work.ReadFreshAsync(() => _store.FindByIdAsync(changeOrderId, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (changeOrder is null)
            {
                return ProjectResult<ChangeOrder>.Failure(S["The change order wasn't found."]);
            }

            if (changeOrder.Status != from)
            {
                return changeOrder.Status == ChangeOrderStatus.Applied && from == ChangeOrderStatus.Submitted
                    ? ProjectResult<ChangeOrder>.Success(changeOrder)
                    : ProjectResult<ChangeOrder>.Failure(S["The change order is {0}, so it can't move that way.", changeOrder.Status]);
            }

            project = await work.ReadFreshAsync(() => _projects.FindByIdAsync(changeOrder.ProjectId, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (project is null || !ProjectLifecycle.IsOpen(project.Status))
            {
                return ProjectResult<ChangeOrder>.Failure(S["The change orders of a closed or cancelled project can't move."]);
            }

            if (await move(project, changeOrder) is { } refused)
            {
                return ProjectResult<ChangeOrder>.Failure(refused);
            }

            await _manager.UpdateAsync(changeOrder, null, cancellationToken);
            moved = true;

            return ProjectResult<ChangeOrder>.Success(changeOrder);
        }, cancellationToken);

        if (!locked.Locked)
        {
            return ProjectResult<ChangeOrder>.Failure(S["The project is being changed by someone else. Try again."]);
        }

        if (moved)
        {
            foreach (var observer in _observers)
            {
                await observer.OnChangeOrderChangedAsync(project, locked.Value.Value, cancellationToken);
            }
        }

        return locked.Value;
    }
}

using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Books, changes and releases allocations (recipe R11): each command takes the lock of every person it touches (in a
/// fixed order), re-reads the allocation from the database inside it, checks a hard booking against the person's capacity
/// counting only confirmed hours, commits before the lock is released (<see cref="LockedChanges"/>), and tells the
/// observers after the save. A booking with an idempotency key that was
/// already booked returns the first booking.
/// </summary>
public sealed class DefaultAllocationService : IAllocationService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);
    private static readonly AllocationKind[] _hard = [AllocationKind.Hard];

    private readonly ICatalogManager<Allocation> _manager;
    private readonly AllocationStore _store;
    private readonly ICapacityService _capacity;
    private readonly IResourcePlanningAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IWorkItemDirectory _workItems;
    private readonly IStaffDirectory _staff;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IEnumerable<IResourcePlanningObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAllocationService"/> class.
    /// </summary>
    public DefaultAllocationService(
        ICatalogManager<Allocation> manager,
        AllocationStore store,
        ICapacityService capacity,
        IResourcePlanningAccessService access,
        IAuthorizationService authorizationService,
        IWorkItemDirectory workItems,
        IStaffDirectory staff,
        IDistributedLock locks,
        ISession session,
        IEnumerable<IResourcePlanningObserver> observers,
        IClock clock,
        ILogger<DefaultAllocationService> logger,
        IStringLocalizer<DefaultAllocationService> stringLocalizer)
    {
        _manager = manager;
        _store = store;
        _capacity = capacity;
        _access = access;
        _authorizationService = authorizationService;
        _workItems = workItems;
        _staff = staff;
        _locks = locks;
        _session = session;
        _observers = observers;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<Allocation> FindAsync(string allocationId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(allocationId) ? Task.FromResult<Allocation>(null) : _manager.FindByIdAsync(allocationId, cancellationToken).AsTask();

    /// <inheritdoc/>
    public async Task<AllocationResult> BookAsync(AllocationRequest request, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await CanManageAsync(actor, Normalize(request.StaffMemberId), cancellationToken))
        {
            return Refused(S["You may not book this person's time."]);
        }

        // The booking is committed before the lock is released, so the next planner's capacity check counts it.
        var locked = await _session.ChangeLockedAsync(_locks, [LockOf(request.StaffMemberId, request.WorkRoleId)], _lockTimeout, _lockExpiration, async _ =>
        {
            if (await _store.FindByIdempotencyKeyAsync(request.IdempotencyKey, cancellationToken) is { } booked)
            {
                return (Result: new AllocationResult { Allocation = booked }, Created: false);
            }

            var created = await _manager.NewAsync(cancellationToken: cancellationToken);
            Apply(created, request);
            created.Status = AllocationStatus.Active;
            created.IdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();

            var check = await CheckAsync(created, actor, cancellationToken);

            if (check is { Succeeded: false })
            {
                return (Result: check, Created: false);
            }

            await _manager.CreateAsync(created, cancellationToken);

            return (Result: new AllocationResult { Allocation = created, OverallocatedDates = check.OverallocatedDates }, Created: true);
        }, cancellationToken);

        if (!locked.Locked)
        {
            return Refused(S["Someone else is changing this person's plan; try again."]);
        }

        if (!locked.Value.Created)
        {
            return locked.Value.Result;
        }

        var allocation = locked.Value.Result.Allocation;
        var overallocated = locked.Value.Result.OverallocatedDates;

        foreach (var observer in _observers)
        {
            await Notify(() => observer.AllocationBookedAsync(allocation, cancellationToken));

            if (overallocated.Count > 0)
            {
                await Notify(() => observer.OverallocationDetectedAsync(allocation.StaffMemberId, overallocated, [allocation], cancellationToken));
            }
        }

        var warnings = request.AssignWorkItem ? await AssignAsync(allocation, actor, cancellationToken) : [];

        return new AllocationResult { Allocation = allocation, OverallocatedDates = overallocated, Warnings = warnings };
    }

    /// <inheritdoc/>
    public async Task<AllocationResult> ChangeAsync(string allocationId, AllocationRequest change, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (await FindAsync(allocationId, cancellationToken) is not { } existing)
        {
            return Refused(S["The allocation was not found."]);
        }

        if (!await CanManageAsync(actor, existing.StaffMemberId, cancellationToken)
            || !await CanManageAsync(actor, Normalize(change.StaffMemberId), cancellationToken))
        {
            return Refused(S["You may not change this person's plan."]);
        }

        Allocation previous = null;

        var locked = await _session.ChangeLockedAsync(_locks, [LockOf(existing.StaffMemberId, existing.WorkRoleId), LockOf(change.StaffMemberId, change.WorkRoleId)], _lockTimeout, _lockExpiration, async work =>
        {
            // Read again inside the lock, from the database: another change may have come first.
            var current = await work.ReadFreshAsync(() => _manager.FindByIdAsync(allocationId, cancellationToken).AsTask(), ResourcePlanningConstants.CollectionName);

            if (current is null || current.Status == AllocationStatus.Released)
            {
                return Refused(S["A released allocation can't be changed."]);
            }

            previous = Copy(current);
            Apply(current, change);

            var check = await CheckAsync(current, actor, cancellationToken);

            if (check is { Succeeded: false })
            {
                return check;
            }

            if (current.Kind != AllocationKind.Hard || check.OverallocatedDates.Count == 0)
            {
                current.Conflict = false;
                current.ConflictUtc = null;
            }

            await _manager.UpdateAsync(current, cancellationToken: cancellationToken);

            return new AllocationResult { Allocation = current, OverallocatedDates = check.OverallocatedDates };
        }, cancellationToken);

        if (!locked.Locked)
        {
            return Refused(S["Someone else is changing this person's plan; try again."]);
        }

        if (!locked.Value.Succeeded)
        {
            return locked.Value;
        }

        var allocation = locked.Value.Allocation;
        var overallocated = locked.Value.OverallocatedDates;

        foreach (var observer in _observers)
        {
            await Notify(() => observer.AllocationChangedAsync(allocation, previous, cancellationToken));

            if (overallocated.Count > 0)
            {
                await Notify(() => observer.OverallocationDetectedAsync(allocation.StaffMemberId, overallocated, [allocation], cancellationToken));
            }
        }

        var warnings = change.AssignWorkItem ? await AssignAsync(allocation, actor, cancellationToken) : [];

        return new AllocationResult { Allocation = allocation, OverallocatedDates = overallocated, Warnings = warnings };
    }

    /// <inheritdoc/>
    public async Task<AllocationResult> ReleaseAsync(string allocationId, string reason, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(allocationId, cancellationToken) is not { } existing)
        {
            return Refused(S["The allocation was not found."]);
        }

        if (!await CanManageAsync(actor, existing.StaffMemberId, cancellationToken))
        {
            return Refused(S["You may not change this person's plan."]);
        }

        var (allocation, released) = await ReleaseOneAsync(allocationId, reason, actor?.Identity?.Name ?? ResourcePlanningActors.System, cancellationToken);

        return allocation is null
            ? Refused(S["Someone else is changing this person's plan; try again."])
            : new AllocationResult { Allocation = allocation, Warnings = released ? [] : [S["The allocation was already released."]] };
    }

    /// <inheritdoc/>
    public async Task<int> ReleaseForWorkItemAsync(RecordRef workItem, string reason, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var allocation in await _store.ListActiveForWorkItemAsync(workItem, cancellationToken))
        {
            if ((await ReleaseOneAsync(allocation.ItemId, reason, ResourcePlanningActors.System, cancellationToken)).Released)
            {
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<DateOnly>> ReevaluateAsync(string staffMemberId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(staffMemberId) || to < from)
        {
            return [];
        }

        var affected = new List<Allocation>();

        var locked = await _session.ChangeLockedAsync(_locks, [LockOf(staffMemberId, null)], _lockTimeout, _lockExpiration, async work =>
        {
            var allocations = (await work.ReadFreshListAsync(() => _store.ListActiveAsync([staffMemberId], from, to, cancellationToken), ResourcePlanningConstants.CollectionName))
                .Where(allocation => allocation.Kind == AllocationKind.Hard)
                .ToList();

            if (allocations.Count == 0)
            {
                return (IReadOnlyList<DateOnly>)[];
            }

            var person = (await _capacity.GetCapacityAsync([staffMemberId], from, to, new CapacityOptions { DemandKinds = _hard }, cancellationToken)).SingleOrDefault();

            IReadOnlyList<DateOnly> dates = person?.Result is { Failed: false } result ? [.. result.OverallocatedDates] : [];

            foreach (var allocation in allocations)
            {
                var conflict = dates.Any(date => date >= allocation.StartDate && date <= allocation.EndDate);

                if (conflict)
                {
                    affected.Add(allocation);
                }

                if (conflict != allocation.Conflict)
                {
                    allocation.Conflict = conflict;
                    allocation.ConflictUtc = conflict ? _clock.UtcNow : null;
                    await _manager.UpdateAsync(allocation, cancellationToken: cancellationToken);
                }
            }

            return dates;
        }, cancellationToken);

        var over = locked.Value ?? [];

        if (over.Count > 0)
        {
            foreach (var observer in _observers)
            {
                await Notify(() => observer.OverallocationDetectedAsync(staffMemberId, over, affected, cancellationToken));
            }
        }

        return over;
    }

    private async Task<(Allocation Allocation, bool Released)> ReleaseOneAsync(string allocationId, string reason, string actor, CancellationToken cancellationToken)
    {
        var existing = await _manager.FindByIdAsync(allocationId, cancellationToken);

        if (existing is null)
        {
            return (null, false);
        }

        var locked = await _session.ChangeLockedAsync(_locks, [LockOf(existing.StaffMemberId, existing.WorkRoleId)], _lockTimeout, _lockExpiration, async work =>
        {
            var current = await work.ReadFreshAsync(() => _manager.FindByIdAsync(allocationId, cancellationToken).AsTask(), ResourcePlanningConstants.CollectionName);

            if (current is null || current.Status == AllocationStatus.Released)
            {
                return (Allocation: current ?? existing, Released: false);
            }

            current.Status = AllocationStatus.Released;
            current.ReleasedUtc = _clock.UtcNow;
            current.ReleasedBy = actor;
            current.ReleaseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            current.Conflict = false;
            await _manager.UpdateAsync(current, cancellationToken: cancellationToken);

            return (Allocation: current, Released: true);
        }, cancellationToken);

        if (!locked.Locked)
        {
            return (null, false);
        }

        if (!locked.Value.Released)
        {
            return locked.Value;
        }

        var allocation = locked.Value.Allocation;

        foreach (var observer in _observers)
        {
            await Notify(() => observer.AllocationReleasedAsync(allocation, cancellationToken));
        }

        return (allocation, true);
    }

    // The shape rules, then for a confirmed booking of a person, their capacity: confirmed hours over capacity on any
    // date of the range need the override permission and a reason.
    private async Task<AllocationResult> CheckAsync(Allocation allocation, ClaimsPrincipal actor, CancellationToken cancellationToken)
    {
        var validation = await _manager.ValidateAsync(allocation, cancellationToken);

        if (!validation.Succeeded)
        {
            return new AllocationResult { Errors = [.. validation.Errors.Select(error => error.ErrorMessage)] };
        }

        if (allocation.Kind != AllocationKind.Hard || string.IsNullOrEmpty(allocation.StaffMemberId))
        {
            return new AllocationResult { Allocation = allocation };
        }

        var person = (await _capacity.GetCapacityAsync([allocation.StaffMemberId], allocation.StartDate, allocation.EndDate, new CapacityOptions
        {
            DemandKinds = _hard,
            ExcludedAllocationIds = [allocation.ItemId],
            ExtraDemands = new Dictionary<string, IReadOnlyList<CapacityDemand>>(StringComparer.Ordinal) { [allocation.StaffMemberId] = [allocation.ToDemand()] },
        }, cancellationToken)).SingleOrDefault();

        if (person is null)
        {
            return Refused(S["The person was not found."]);
        }

        if (person.Result.Failed)
        {
            return Refused(person.Result.Error == ResourcePlanningConstants.CapacityErrors.NoWorkingDays
                ? S["The range has no working day of {0}'s to spread the hours over.", person.DisplayName]
                : S["{0}'s capacity can't be worked out ({1}).", person.DisplayName, person.Result.Error]);
        }

        var over = person.Result.OverallocatedDates.ToList();

        if (over.Count == 0)
        {
            return new AllocationResult { Allocation = allocation };
        }

        var dates = string.Join(", ", over.Select(date => date.ToString("d", CultureInfo.CurrentCulture)));

        if (actor is not null && !await _authorizationService.AuthorizeAsync(actor, ResourcePlanningPermissions.OverrideOverallocation))
        {
            return new AllocationResult
            {
                Errors = [S["Confirming these hours takes {0} over capacity on {1}. Book them as tentative, or ask someone who may override.", person.DisplayName, dates]],
                OverallocatedDates = over,
                RequiresOverride = true,
            };
        }

        if (string.IsNullOrEmpty(allocation.OverrideReason))
        {
            return new AllocationResult
            {
                Errors = [S["Confirming these hours takes {0} over capacity on {1}. Give a reason to book them anyway.", person.DisplayName, dates]],
                OverallocatedDates = over,
                RequiresOverride = true,
            };
        }

        allocation.OverriddenBy = actor?.Identity?.Name ?? ResourcePlanningActors.System;

        return new AllocationResult { Allocation = allocation, OverallocatedDates = over };
    }

    // Fills a role demand: gives the work to the person through its source. A refusal doesn't undo the booking.
    private async Task<IReadOnlyList<string>> AssignAsync(Allocation allocation, ClaimsPrincipal actor, CancellationToken cancellationToken)
    {
        if (allocation.WorkItem.IsEmpty || string.IsNullOrEmpty(allocation.StaffMemberId))
        {
            return [];
        }

        var member = (await _staff.GetAsync([allocation.StaffMemberId], cancellationToken)).GetValueOrDefault(allocation.StaffMemberId);
        var result = await _workItems.AssignAsync(allocation.WorkItem, new WorkItemPerson(allocation.StaffMemberId, member?.UserId), actor, cancellationToken);

        return result.Succeeded ? [] : [.. result.Errors];
    }

    // A null actor is the site itself, such as a workflow task, which its configuration trusts.
    private async Task<bool> CanManageAsync(ClaimsPrincipal actor, string staffMemberId, CancellationToken cancellationToken)
        => actor is null || await _access.CanManageAsync(actor, staffMemberId, cancellationToken);

    private async Task Notify(Func<Task> notify)
    {
        try
        {
            await notify();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "A resource planning observer failed.");
        }
    }

    private static void Apply(Allocation allocation, AllocationRequest request)
    {
        allocation.WorkItem = request.WorkItem;
        allocation.StaffMemberId = Normalize(request.StaffMemberId);
        allocation.WorkRoleId = Normalize(request.WorkRoleId);
        allocation.StartDate = request.StartDate;
        allocation.EndDate = request.EndDate;
        allocation.MinutesPerDay = request.MinutesPerDay;
        allocation.TotalMinutes = request.TotalMinutes;
        allocation.Kind = request.Kind;
        allocation.OverrideReason = request.OverrideReason;
        allocation.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
    }

    private static Allocation Copy(Allocation allocation)
        => new()
        {
            ItemId = allocation.ItemId,
            WorkItem = allocation.WorkItem,
            StaffMemberId = allocation.StaffMemberId,
            WorkRoleId = allocation.WorkRoleId,
            StartDate = allocation.StartDate,
            EndDate = allocation.EndDate,
            MinutesPerDay = allocation.MinutesPerDay,
            TotalMinutes = allocation.TotalMinutes,
            Kind = allocation.Kind,
            Status = allocation.Status,
            Notes = allocation.Notes,
            OverrideReason = allocation.OverrideReason,
        };

    private static string Normalize(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string LockOf(string staffMemberId, string workRoleId)
        => !string.IsNullOrWhiteSpace(staffMemberId)
            ? ResourcePlanningConstants.LockPrefix + "Staff." + staffMemberId.Trim()
            : ResourcePlanningConstants.LockPrefix + "Role." + (workRoleId?.Trim() ?? string.Empty);

    private static AllocationResult Refused(string error)
        => new() { Errors = [error] };
}

/// <summary>
/// Who changes allocations when no person does.
/// </summary>
public static class ResourcePlanningActors
{
    /// <summary>
    /// The site itself, such as when cancelled work releases its allocations.
    /// </summary>
    public const string System = "System";
}

using System.Globalization;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NodaTime;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Tracks people's time, under a lock per person, and totals it by category.
/// </summary>
public sealed class DefaultTimeTrackerService : ITimeTrackerService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly TimeEntryStore _entries;
    private readonly TimeStageStore _stages;
    private readonly TimeCategoryStore _categories;
    private readonly TimeEntryRules _rules;
    private readonly TimeEntrySynchronizer _synchronizer;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;
    private readonly IEnumerable<ITimeEntryObserver> _observers;
    private readonly IEnumerable<global::OrchardCore.Modules.ILocalClock> _localClocks;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTimeTrackerService"/> class.
    /// </summary>
    public DefaultTimeTrackerService(
        TimeEntryStore entries,
        TimeStageStore stages,
        TimeCategoryStore categories,
        TimeEntryRules rules,
        TimeEntrySynchronizer synchronizer,
        ISession session,
        IDistributedLock distributedLock,
        IEnumerable<ITimeEntryObserver> observers,
        IEnumerable<global::OrchardCore.Modules.ILocalClock> localClocks,
        IClock clock,
        ILogger<DefaultTimeTrackerService> logger,
        IStringLocalizer<DefaultTimeTrackerService> stringLocalizer)
    {
        _entries = entries;
        _stages = stages;
        _categories = categories;
        _rules = rules;
        _synchronizer = synchronizer;
        _session = session;
        _distributedLock = distributedLock;
        _observers = observers;
        _localClocks = localClocks;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerStatus> GetStatusAsync(string userId, CancellationToken cancellationToken = default)
        => new() { UserId = userId, Open = await OpenEntryAsync(userId, cancellationToken) };

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> SwitchAsync(string userId, string userName, string stageId, string source, string actor, string sourceRef = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return TimeTrackerResult.Fail(S["Choose whose time it is."]);
        }

        if (await _rules.FindClockAsync(userId, cancellationToken) is { } keeper)
        {
            return TimeTrackerResult.Fail(S["Your time is kept by {0}.", keeper.Name]);
        }

        var stage = await FindStageAsync(stageId, cancellationToken);

        if (stage is null)
        {
            return TimeTrackerResult.Fail(S["Choose a stage that is in use."]);
        }

        await using var locker = await LockAsync(userId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var now = TimeEntrySpans.Trim(_clock.UtcNow);
        var open = await OpenEntryAsync(userId, cancellationToken);

        // The same stage for something else, such as another ticket, is a new entry.
        if (open?.StageId == stage.ItemId && string.Equals(open.SourceRef, sourceRef, StringComparison.Ordinal))
        {
            return new TimeTrackerResult { Entry = open };
        }

        if (await _rules.FindLockAsync(userId, now, now.AddMinutes(1), cancellationToken) is { } locked)
        {
            return TimeTrackerResult.Fail(locked);
        }

        // Checked before the open entry ends, so a refused switch changes nothing.
        var probe = new TimeEntry
        {
            UserId = userId,
            StageId = stage.ItemId,
            StartUtc = open?.EndUtc ?? now,
            Source = source ?? TimeTrackerConstants.Sources.Self,
            SourceRef = sourceRef,
        };

        if (await _rules.FindInvalidAsync(probe, cancellationToken) is { } invalid)
        {
            return TimeTrackerResult.Fail(invalid);
        }

        if (open is not null)
        {
            open.EndUtc = now < open.StartUtc ? open.StartUtc : now;
            await _entries.UpdateAsync(open, cancellationToken);
        }

        var entry = new TimeEntry
        {
            ItemId = CrestApps.Core.UniqueId.GenerateId(),
            UserId = userId,
            UserName = userName ?? open?.UserName,
            StageId = stage.ItemId,
            StartUtc = open?.EndUtc ?? now,
            Source = source ?? TimeTrackerConstants.Sources.Self,
            SourceRef = sourceRef,
            CreatedBy = actor,
            CreatedUtc = now,
        };

        await _rules.ApplyDefaultsAsync(entry, cancellationToken);
        await _rules.ChargeAsync(entry, cancellationToken);
        await _entries.CreateAsync(entry, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        if (open is not null)
        {
            await NotifyAsync(TimeEntryChangeKind.Ended, open, null, actor, null, cancellationToken);
        }

        await NotifyAsync(TimeEntryChangeKind.Created, entry, null, actor, null, cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> ClockOutAsync(string userId, string actor, CancellationToken cancellationToken = default)
    {
        await using var locker = await LockAsync(userId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var open = await OpenEntryAsync(userId, cancellationToken);

        if (open is null)
        {
            return TimeTrackerResult.Fail(S["Not clocked in."]);
        }

        if (open.ManagedBy is not null && await _rules.FindClockAsync(userId, cancellationToken) is { } keeper)
        {
            return TimeTrackerResult.Fail(S["Your time is kept by {0}.", keeper.Name]);
        }

        var now = TimeEntrySpans.Trim(_clock.UtcNow);

        open.EndUtc = now < open.StartUtc ? open.StartUtc : now;
        await _entries.UpdateAsync(open, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
        await NotifyAsync(TimeEntryChangeKind.Ended, open, null, actor, null, cancellationToken);

        return new TimeTrackerResult { Entry = open };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> AddAsync(TimeEntry entry, string actor, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrEmpty(entry.UserId))
        {
            return TimeTrackerResult.Fail(S["Choose whose time it is."]);
        }

        if (entry.EndUtc is null)
        {
            return TimeTrackerResult.Fail(S["An added entry needs its end; to start one now, switch stage."]);
        }

        await using var locker = await LockAsync(entry.UserId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        entry.ItemId ??= CrestApps.Core.UniqueId.GenerateId();
        entry.StartUtc = TimeEntrySpans.Trim(entry.StartUtc);
        entry.EndUtc = TimeEntrySpans.Trim(entry.EndUtc.Value);
        entry.Source ??= TimeTrackerConstants.Sources.Manager;
        entry.CreatedBy ??= actor;
        entry.CreatedUtc = _clock.UtcNow;

        await _rules.ApplyDefaultsAsync(entry, cancellationToken);

        var errors = await ValidateAsync(entry, cancellationToken);

        if (errors.Count == 0 && await _rules.FindLockAsync(entry.UserId, entry.StartUtc, entry.EndUtc.Value, cancellationToken) is { } locked)
        {
            errors.Add(locked);
        }

        if (errors.Count > 0)
        {
            return new TimeTrackerResult { Entry = entry, Errors = errors };
        }

        if (!string.IsNullOrWhiteSpace(reason))
        {
            entry.Note ??= reason.Trim();
        }

        await _rules.ChargeAsync(entry, cancellationToken);
        await _entries.CreateAsync(entry, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
        await NotifyAsync(TimeEntryChangeKind.Created, entry, null, actor, reason, cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> InsertAsync(TimeEntry entry, string actor, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrEmpty(entry.UserId))
        {
            return TimeTrackerResult.Fail(S["Choose whose time it is."]);
        }

        if (entry.EndUtc is null)
        {
            return TimeTrackerResult.Fail(S["An added entry needs its end; to start one now, switch stage."]);
        }

        if (await _rules.FindClockAsync(entry.UserId, cancellationToken) is { } keeper)
        {
            return TimeTrackerResult.Fail(S["Your time is kept by {0}.", keeper.Name]);
        }

        await using var locker = await LockAsync(entry.UserId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var now = _clock.UtcNow;

        entry.ItemId ??= CrestApps.Core.UniqueId.GenerateId();
        entry.StartUtc = TimeEntrySpans.Trim(entry.StartUtc);
        entry.EndUtc = TimeEntrySpans.Trim(entry.EndUtc.Value);
        entry.Source ??= TimeTrackerConstants.Sources.Manager;
        entry.CreatedBy ??= actor;
        entry.CreatedUtc = now;

        await _rules.ApplyDefaultsAsync(entry, cancellationToken);

        if (await CheckInsertAsync(entry, now, cancellationToken) is { } refused)
        {
            return refused;
        }

        var start = entry.StartUtc;
        var end = entry.EndUtc.Value;
        var covered = (await _session.Query<TimeEntry, TimeEntryIndex>(index => index.UserId == entry.UserId && index.StartUtc < end && index.EndUtc > start, collection: TimeTrackerConstants.CollectionName)
            .ListAsync(cancellationToken)).ToList();

        if (await CheckCoveredAsync(entry, covered, cancellationToken) is { } blocked)
        {
            return blocked;
        }

        var (edited, created, deleted) = await CutAroundAsync(covered, start, end, now, actor, reason, cancellationToken);

        await _rules.ChargeAsync(entry, cancellationToken);
        await _entries.CreateAsync(entry, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var (changed, before) in edited)
        {
            await NotifyAsync(TimeEntryChangeKind.Edited, changed, before, actor, reason, cancellationToken);
        }

        foreach (var removed in deleted)
        {
            await NotifyAsync(TimeEntryChangeKind.Deleted, removed, null, actor, reason, cancellationToken);
        }

        foreach (var rest in created)
        {
            await NotifyAsync(TimeEntryChangeKind.Created, rest, null, actor, reason, cancellationToken);
        }

        await NotifyAsync(TimeEntryChangeKind.Created, entry, null, actor, reason, cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> UpdateAsync(string entryId, string stageId, DateTime startUtc, DateTime? endUtc, string note, string actor, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return TimeTrackerResult.Fail(S["Say why the time is changed."]);
        }

        var found = await FindAsync(entryId, cancellationToken);

        if (found is null)
        {
            return TimeTrackerResult.Fail(S["The entry doesn't exist."]);
        }

        if (await KeptElsewhereAsync(found, cancellationToken) is { } kept)
        {
            return kept;
        }

        await using var locker = await LockAsync(found.UserId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var entry = await FindAsync(entryId, cancellationToken);

        if (!string.IsNullOrEmpty(entry.BilledInvoiceId))
        {
            return TimeTrackerResult.Fail(S["This time is billed on an invoice, so it can't be changed. Take it off the invoice first."]);
        }

        var before = await DescribeAsync(entry, cancellationToken);

        if (entry.EndUtc is not null && endUtc is null)
        {
            return TimeTrackerResult.Fail(S["An entry that has ended needs its end."]);
        }

        // Neither the time it was nor the time it becomes may be in a locked period.
        if (await _rules.FindLockAsync(entry.UserId, entry.StartUtc, entry.EndUtc ?? _clock.UtcNow, cancellationToken) is { } lockedBefore)
        {
            return TimeTrackerResult.Fail(lockedBefore);
        }

        if (await _rules.FindLockAsync(entry.UserId, TimeEntrySpans.Trim(startUtc), endUtc ?? _clock.UtcNow, cancellationToken) is { } lockedAfter)
        {
            return TimeTrackerResult.Fail(lockedAfter);
        }

        entry.StageId = stageId;
        entry.StartUtc = TimeEntrySpans.Trim(startUtc);
        entry.EndUtc = endUtc is null ? null : TimeEntrySpans.Trim(endUtc.Value);
        entry.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        var errors = await ValidateAsync(entry, cancellationToken);

        if (errors.Count > 0)
        {
            return new TimeTrackerResult { Entry = entry, Errors = errors };
        }

        entry.Changes.Add(new TimeEntryChange { Utc = _clock.UtcNow, By = actor, Reason = reason.Trim(), Before = before });
        await _entries.UpdateAsync(entry, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
        await NotifyAsync(TimeEntryChangeKind.Edited, entry, before, actor, reason.Trim(), cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> SetBilledAsync(string entryId, string invoiceId, string lineId, CancellationToken cancellationToken = default)
    {
        var entry = string.IsNullOrEmpty(entryId) ? null : await FindAsync(entryId, cancellationToken);

        if (entry is null)
        {
            return TimeTrackerResult.Fail(S["The entry doesn't exist."]);
        }

        if (!string.IsNullOrEmpty(invoiceId))
        {
            if (entry.IsOpen)
            {
                return TimeTrackerResult.Fail(S["Time still running can't be billed."]);
            }

            // Submitted time is billed by its approval's posting; billing it by hand too would bill it twice.
            if (entry.ApprovalState != TimeEntryApprovalState.Open && !string.Equals(entry.BilledInvoiceId, invoiceId, StringComparison.Ordinal))
            {
                return TimeTrackerResult.Fail(S["This time is submitted for approval, so it is billed when its period is posted."]);
            }

            if (!string.IsNullOrEmpty(entry.BilledInvoiceId) && !string.Equals(entry.BilledInvoiceId, invoiceId, StringComparison.Ordinal))
            {
                return TimeTrackerResult.Fail(S["This time is billed on another invoice already."]);
            }
        }

        // From now on others may bill it, or count it, again.
        if (string.IsNullOrEmpty(invoiceId) && !string.IsNullOrEmpty(entry.BilledInvoiceId))
        {
            entry.ReleasedUtc = _clock.UtcNow;
        }

        entry.BilledInvoiceId = string.IsNullOrEmpty(invoiceId) ? null : invoiceId;
        entry.BilledLineId = string.IsNullOrEmpty(invoiceId) ? null : lineId;

        await _entries.UpdateAsync(entry, cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> SetWorkRoleAsync(string entryId, string workRoleId, string actor, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return TimeTrackerResult.Fail(S["Say why the time is changed."]);
        }

        var found = await FindAsync(entryId, cancellationToken);

        if (found is null)
        {
            return TimeTrackerResult.Fail(S["The entry doesn't exist."]);
        }

        await using var locker = await LockAsync(found.UserId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var entry = await FindAsync(entryId, cancellationToken);
        var roleId = string.IsNullOrWhiteSpace(workRoleId) ? null : workRoleId.Trim();

        if (string.Equals(entry.WorkRoleId, roleId, StringComparison.Ordinal))
        {
            return new TimeTrackerResult { Entry = entry };
        }

        if (!string.IsNullOrEmpty(entry.BilledInvoiceId))
        {
            return TimeTrackerResult.Fail(S["This time is billed on an invoice, so it can't be changed. Take it off the invoice first."]);
        }

        if (await _rules.FindLockAsync(entry.UserId, entry.StartUtc, entry.EndUtc ?? _clock.UtcNow, cancellationToken) is { } locked)
        {
            return TimeTrackerResult.Fail(locked);
        }

        var before = await DescribeAsync(entry, cancellationToken);

        entry.WorkRoleId = roleId;
        entry.Changes.Add(new TimeEntryChange { Utc = _clock.UtcNow, By = actor, Reason = reason.Trim(), Before = before });
        await _entries.UpdateAsync(entry, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
        await NotifyAsync(TimeEntryChangeKind.Edited, entry, before, actor, reason.Trim(), cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> DeleteAsync(string entryId, string actor, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return TimeTrackerResult.Fail(S["Say why the time is removed."]);
        }

        var entry = await FindAsync(entryId, cancellationToken);

        if (entry is null)
        {
            return TimeTrackerResult.Fail(S["The entry doesn't exist."]);
        }

        if (await KeptElsewhereAsync(entry, cancellationToken) is { } kept)
        {
            return kept;
        }

        if (!string.IsNullOrEmpty(entry.BilledInvoiceId))
        {
            return TimeTrackerResult.Fail(S["This time is billed on an invoice, so it can't be removed. Take it off the invoice first."]);
        }

        if (await _rules.FindLockAsync(entry.UserId, entry.StartUtc, entry.EndUtc ?? _clock.UtcNow, cancellationToken) is { } locked)
        {
            return TimeTrackerResult.Fail(locked);
        }

        var before = await DescribeAsync(entry, cancellationToken);

        await _entries.DeleteAsync(entry, cancellationToken);
        await NotifyAsync(TimeEntryChangeKind.Deleted, entry, before, actor, reason.Trim(), cancellationToken);

        return new TimeTrackerResult { Entry = entry };
    }

    /// <inheritdoc/>
    public async Task<TimeEntry> FindAsync(string entryId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(entryId) ? null : await _entries.FindByIdAsync(entryId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TimeEntry>> ListAsync(TimeEntryQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var search = TimeEntrySearch.Apply(_session.Query<TimeEntry, TimeEntryIndex>(collection: TimeTrackerConstants.CollectionName), query);

        return [.. await search.OrderBy(index => index.StartUtc).ListAsync(cancellationToken)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TimeTotalsRow>> GetTotalsAsync(TimeEntryQuery query, string timeZoneId, bool byDay, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var entries = await ListAsync(query, cancellationToken);
        return TimeTotalsCalculator.Calculate(
            entries,
            (await _stages.GetAllAsync(cancellationToken)).ToDictionary(stage => stage.ItemId, StringComparer.Ordinal),
            (await _categories.GetAllAsync(cancellationToken)).Where(category => category.Enabled).ToDictionary(category => category.ItemId, category => category.Factor, StringComparer.Ordinal),
            query,
            DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId ?? string.Empty) ?? DateTimeZone.Utc,
            byDay,
            _clock.UtcNow);
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> SyncAsync(TimeEntrySync sync, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sync);

        if (string.IsNullOrEmpty(sync.UserId) || string.IsNullOrEmpty(sync.ManagedBy) || sync.BuildAsync is null)
        {
            return TimeTrackerResult.Fail(S["Choose whose time it is and the clock that keeps it."]);
        }

        await using var locker = await LockAsync(sync.UserId);

        if (locker is null)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        var ended = await _synchronizer.SyncAsync(sync, cancellationToken);

        foreach (var left in ended)
        {
            await NotifyAsync(TimeEntryChangeKind.Ended, left, null, sync.ManagedBy, null, cancellationToken);
        }

        return new TimeTrackerResult();
    }

    // A clock that keeps an entry corrects it itself, then syncs it again.
    private async Task<TimeTrackerResult> KeptElsewhereAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(entry.ManagedBy))
        {
            return null;
        }

        return TimeTrackerResult.Fail(S["This time comes from {0}; correct it there.", await _rules.NameClockAsync(entry.ManagedBy, cancellationToken)]);
    }

    // Why an entry can't be added over other time, or null when it can.
    private async Task<TimeTrackerResult> CheckInsertAsync(TimeEntry entry, DateTime now, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (await _rules.FindLockAsync(entry.UserId, entry.StartUtc, entry.EndUtc.Value, cancellationToken) is { } locked)
        {
            return TimeTrackerResult.Fail(locked);
        }

        if (await FindStageAsync(entry.StageId, cancellationToken) is null)
        {
            errors.Add(S["Choose a stage that is in use."]);
        }

        if (await _rules.FindInvalidAsync(entry, cancellationToken) is { } invalid)
        {
            errors.Add(invalid);
        }

        if (entry.EndUtc <= entry.StartUtc)
        {
            errors.Add(S["The entry must end after it starts."]);
        }
        else if (entry.EndUtc > now.AddMinutes(1))
        {
            errors.Add(S["Time can't be recorded in the future."]);
        }

        return errors.Count > 0 ? new TimeTrackerResult { Entry = entry, Errors = errors } : null;
    }

    // Why the time an entry covers can't make place for it, or null when it can.
    private async Task<TimeTrackerResult> CheckCoveredAsync(TimeEntry entry, List<TimeEntry> covered, CancellationToken cancellationToken)
    {
        // Time another clock keeps is corrected there, and time of the same source (another record's) is never moved.
        if (covered.FirstOrDefault(other => other.ManagedBy is not null) is { } kept)
        {
            return await KeptElsewhereAsync(kept, cancellationToken);
        }

        if (covered.FirstOrDefault(other => string.Equals(other.Source, entry.Source, StringComparison.Ordinal)) is { } same)
        {
            return TimeTrackerResult.Fail(S["It overlaps other time from {0} to {1}.", await LocalAsync(same.StartUtc), same.IsOpen ? S["now"].Value : await LocalAsync(same.EndUtc.Value)]);
        }

        // Billed time isn't changed until its invoice lets it go. Cut in two, only its first piece would say that it is
        // billed, and the rest would be billed again.
        if (covered.FirstOrDefault(other => !string.IsNullOrEmpty(other.BilledInvoiceId)) is { } billed)
        {
            return TimeTrackerResult.Fail(S["It overlaps time from {0} to {1} that is billed on an invoice, so it can't be added. Take that time off the invoice first.", await LocalAsync(billed.StartUtc), billed.IsOpen ? S["now"].Value : await LocalAsync(billed.EndUtc.Value)]);
        }

        return null;
    }

    // Shortens, splits or removes the time a span covers.
    private async Task<(List<(TimeEntry Entry, string Before)> Edited, List<TimeEntry> Created, List<TimeEntry> Deleted)> CutAroundAsync(List<TimeEntry> covered, DateTime start, DateTime end, DateTime now, string actor, string reason, CancellationToken cancellationToken)
    {
        var open = TimeTrackerIndexProvider.OpenEnd;
        var edited = new List<(TimeEntry Entry, string Before)>();
        var created = new List<TimeEntry>();
        var deleted = new List<TimeEntry>();

        foreach (var other in covered)
        {
            var pieces = TimeEntrySpans.Subtract(other.StartUtc, other.EndUtc ?? open, [(start, end)]).ToList();

            if (pieces.Count == 0)
            {
                await _entries.DeleteAsync(other, cancellationToken);
                deleted.Add(other);

                continue;
            }

            var before = await DescribeAsync(other, cancellationToken);

            other.StartUtc = pieces[0].Start;
            other.EndUtc = pieces[0].End == open ? null : pieces[0].End;
            other.Changes.Add(new TimeEntryChange { Utc = now, By = actor, Reason = reason, Before = before });
            await _entries.UpdateAsync(other, cancellationToken);
            edited.Add((other, before));

            if (pieces.Count > 1)
            {
                var rest = TimeEntrySpans.Copy(other, pieces[1].Start, pieces[1].End == open ? null : pieces[1].End);

                rest.CreatedBy = actor;

                await _entries.CreateAsync(rest, cancellationToken);
                created.Add(rest);
            }
        }

        return (edited, created, deleted);
    }

    private async Task<List<string>> ValidateAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (await FindStageAsync(entry.StageId, cancellationToken, includeDisabled: true) is null)
        {
            errors.Add(S["Choose a stage."]);
        }

        if (entry.EndUtc is { } end && end <= entry.StartUtc)
        {
            errors.Add(S["The entry must end after it starts."]);
        }

        if (entry.StartUtc > _clock.UtcNow.AddMinutes(1))
        {
            errors.Add(S["Time can't be recorded in the future."]);
        }

        if (await _rules.FindInvalidAsync(entry, cancellationToken) is { } invalid)
        {
            errors.Add(invalid);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var end2 = entry.EndUtc ?? TimeTrackerIndexProvider.OpenEnd;
        var overlapping = await _session.QueryIndex<TimeEntryIndex>(index => index.UserId == entry.UserId && index.ItemId != entry.ItemId && index.StartUtc < end2 && index.EndUtc > entry.StartUtc, collection: TimeTrackerConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (overlapping is not null)
        {
            errors.Add(S["It overlaps other time from {0} to {1}.", await LocalAsync(overlapping.StartUtc), overlapping.IsOpen ? S["now"].Value : await LocalAsync(overlapping.EndUtc)]);
        }

        return errors;
    }

    private async Task<string> LocalAsync(DateTime utc)
        => (await ToLocalAsync(utc)).ToString("ddd d MMM HH:mm:ss", CultureInfo.CurrentCulture);

    // In the site's time when there is a site; tests and tools without one get UTC.
    private async Task<DateTime> ToLocalAsync(DateTime utc)
        => _localClocks.FirstOrDefault() is { } clock
            ? (await clock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).DateTime
            : utc;

    private async Task<string> DescribeAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        var stage = await FindStageAsync(entry.StageId, cancellationToken, includeDisabled: true);
        var start = (await ToLocalAsync(entry.StartUtc)).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var end = entry.EndUtc is { } endUtc
            ? (await ToLocalAsync(endUtc)).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : "open";

        return $"{stage?.Name ?? entry.StageId} {start}-{end}";
    }

    private async Task<TimeStage> FindStageAsync(string stageId, CancellationToken cancellationToken, bool includeDisabled = false)
    {
        var stage = string.IsNullOrEmpty(stageId) ? null : await _stages.FindByIdAsync(stageId, cancellationToken);

        return stage is not null && (includeDisabled || stage.Enabled) ? stage : null;
    }

    private async Task<TimeEntry> OpenEntryAsync(string userId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId)
            ? null
            : await _session.Query<TimeEntry, TimeEntryIndex>(index => index.UserId == userId && index.IsOpen, collection: TimeTrackerConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

    private async Task<ILocker> LockAsync(string userId)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(TimeTrackerConstants.UserLockPrefix + userId, _lockTimeout, _lockExpiration);

        return locked ? locker : null;
    }

    private async Task NotifyAsync(TimeEntryChangeKind kind, TimeEntry entry, string before, string actor, string reason, CancellationToken cancellationToken)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await observer.OnChangedAsync(kind, entry, before, actor, reason, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A time entry observer failed on {Kind}.", kind);
            }
        }
    }
}

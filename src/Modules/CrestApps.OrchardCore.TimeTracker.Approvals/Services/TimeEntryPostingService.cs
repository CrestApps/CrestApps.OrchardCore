using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Models;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The default <see cref="ITimeEntryPostingService"/> (R11): posting runs under a lock per approval and re-reads the
/// approval inside it; every billable item has an id made from its entry, so posting again, or two postings at once,
/// make each item once; everything is saved before the lock is released and observers hear after.
/// </summary>
internal sealed class TimeEntryPostingService : ITimeEntryPostingService
{
    /// <summary>
    /// The source type of the billable items posting makes; their source id is the entry's id.
    /// </summary>
    public const string SourceType = TimeTrackerConstants.EntryRecordKind;

    /// <summary>
    /// The error of billable minutes without a customer to bill.
    /// </summary>
    public const string NoCustomer = "no-customer";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly TimeApprovalStore _approvals;
    private readonly TimeEntryStore _entries;
    private readonly ITimeTrackerService _tracker;
    private readonly TimeEntryPricer _pricer;
    private readonly TimeEntryBiller _biller;
    private readonly IEnumerable<ITimeChargeCoverageProvider> _coverage;
    private readonly IEnumerable<ITimeApprovalObserver> _observers;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public TimeEntryPostingService(
        TimeApprovalStore approvals,
        TimeEntryStore entries,
        ITimeTrackerService tracker,
        TimeEntryPricer pricer,
        TimeEntryBiller biller,
        IEnumerable<ITimeChargeCoverageProvider> coverage,
        IEnumerable<ITimeApprovalObserver> observers,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<TimeEntryPostingService> logger,
        IStringLocalizer<TimeEntryPostingService> stringLocalizer)
    {
        _approvals = approvals;
        _entries = entries;
        _tracker = tracker;
        _pricer = pricer;
        _biller = biller;
        _coverage = coverage;
        _observers = observers;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gives the name of the lock a period is posted under; a recall takes it too, so the period's charges are never made
    /// while they are withdrawn.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <returns>The name.</returns>
    public static string LockKeyOf(string approvalId)
        => "TIMETRACKER_POST_" + approvalId;

    /// <summary>
    /// Gives the id of a billable item from its key: the same key always gives the same id.
    /// </summary>
    /// <param name="key">The key, such as <c>time:{entryId}</c>.</param>
    /// <returns>The id, 26 characters.</returns>
    public static string ItemIdOf(string key)
        => StableIds.From(key);

    public async Task<TimePostingResult> PostAsync(string approvalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(approvalId))
        {
            return Failed(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockKeyOf(approvalId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Failed(TimeApprovalErrors.Busy, S["The period is being posted. Try again."]);
        }

        await using (locker)
        {
            // As it is stored, not the copy read before the lock: the period may be recalled since.
            if (await _approvals.FindCommittedAsync(approvalId, cancellationToken) is not { } approval)
            {
                return Failed(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
            }

            if (approval.Status is not (TimeApprovalStatus.Approved or TimeApprovalStatus.Posted))
            {
                return Failed(TimeApprovalErrors.NotApproved, S["Only approved time is posted."]);
            }

            var entries = await EntriesOfAsync(approval, cancellationToken);
            var pricing = await _pricer.PriceAsync(approval, entries, cancellationToken);

            if (pricing.Error is not null)
            {
                return await FailAsync(approval, pricing.Code, pricing.Error, cancellationToken);
            }

            var snapshots = pricing.Snapshots;

            // The cover of each record the billable time is charged to.
            var covers = new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

            foreach (var group in entries.Where(entry => !entry.ChargedTo.IsEmpty && snapshots.ContainsKey(entry.ItemId)).GroupBy(entry => entry.ChargedTo.ToString(), StringComparer.Ordinal))
            {
                var chargedTo = group.First().ChargedTo;
                var provider = _coverage.FirstOrDefault(candidate => string.Equals(candidate.RecordKind, chargedTo.Kind, StringComparison.OrdinalIgnoreCase));

                covers[group.Key] = provider is null
                    ? new TimeChargeCoverage { Kind = TimeCoverageKind.None }
                    : await provider.GetCoverageAsync(chargedTo, [.. group], cancellationToken) ?? new TimeChargeCoverage { Kind = TimeCoverageKind.None };
            }

            var calculation = TimeEntryPostingCalculator.Calculate(pricing.Entries, covers);

            if (calculation.Error is not null)
            {
                return await FailAsync(approval, calculation.Error, S["The period's time can't be posted: {0}.", calculation.Error], cancellationToken);
            }

            var billed = calculation.Items.ToDictionary(item => item.EntryId, item => item.Minutes, StringComparer.Ordinal);
            var posted = new List<(TimeEntry Entry, int Minutes)>();
            var parties = new Dictionary<string, (RecordRef Party, string Name)>(StringComparer.Ordinal);

            // Every billed minute needs a customer; nothing is written until each has one.
            foreach (var entry in entries.Where(entry => billed.ContainsKey(entry.ItemId)))
            {
                var cover = entry.ChargedTo.IsEmpty ? null : covers.GetValueOrDefault(entry.ChargedTo.ToString());
                var party = cover?.Party is { IsEmpty: false } coverParty ? coverParty : await _pricer.PartyOfAsync(entry, cancellationToken);

                if (_biller.Bills && party.IsEmpty)
                {
                    return await FailAsync(approval, NoCustomer, S["The time of {0} on {1} has billable minutes but no customer: charge it to an agreement or log it on a record with an account.", entry.UserName ?? entry.UserId, TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId).ToString("d", CultureInfo.CurrentCulture)], cancellationToken);
                }

                parties[entry.ItemId] = (party, cover?.PartyName);
            }

            foreach (var entry in entries)
            {
                var minutes = billed.GetValueOrDefault(entry.ItemId);
                var posting = entry.TryGet<TimeEntryPosting>(out var saved) ? saved : new TimeEntryPosting();
                var changed = posting.BilledMinutes != minutes || entry.ApprovalState != TimeEntryApprovalState.Posted;

                snapshots.TryGetValue(entry.ItemId, out var snapshot);

                if (pricing.Taken.Contains(entry.ItemId))
                {
                    changed = true;
                }

                if (_biller.Bills)
                {
                    await _biller.BillAsync(approval, entry, posting, minutes, snapshot, parties.GetValueOrDefault(entry.ItemId), cancellationToken);
                }

                posting.BilledMinutes = minutes;
                entry.Put(posting);
                entry.PostedBillableItemId = posting.Items.Count > 0 ? posting.Items[0].ItemId : null;
                entry.ApprovalState = TimeEntryApprovalState.Posted;
                await _entries.UpdateAsync(entry, cancellationToken);

                if (changed)
                {
                    posted.Add((entry, minutes));
                }
            }

            var firstPosting = approval.Status != TimeApprovalStatus.Posted;

            approval.Status = TimeApprovalStatus.Posted;
            approval.PostedUtc ??= _clock.UtcNow;
            approval.PostingError = null;
            approval.ModifiedUtc = _clock.UtcNow;

            if (firstPosting)
            {
                approval.History.Add(new TimeApprovalChange { Utc = _clock.UtcNow, Action = TimeApprovalActions.Posted });
            }

            await _approvals.UpdateAsync(approval, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var (entry, minutes) in posted)
            {
                await NotifyAsync(observer => observer.OnEntryPostedAsync(approval, entry, minutes, cancellationToken));
            }

            if (firstPosting)
            {
                await NotifyAsync(observer => observer.OnChangedAsync(TimeApprovalActions.Posted, approval, null, cancellationToken));
            }

            return new TimePostingResult
            {
                BilledMinutes = billed,
                BillRates = snapshots.ToDictionary(pair => pair.Key, pair => pair.Value.BillRate, StringComparer.Ordinal),
            };
        }
    }

    public async Task<string> WithdrawAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(entries);

        if (await _biller.WithdrawAsync(entries, cancellationToken) is { } refused)
        {
            return refused;
        }

        // Unapproved time is not unbilled work; the snapshots stay, they never change once taken.
        foreach (var entry in entries.Where(entry => entry.TryGet<TimeEntryPosting>(out _)))
        {
            entry.Put(new TimeEntryPosting());
            entry.PostedBillableItemId = null;
            await _entries.UpdateAsync(entry, cancellationToken);
        }

        return null;
    }

    private async Task<IReadOnlyList<TimeEntry>> EntriesOfAsync(TimeApproval approval, CancellationToken cancellationToken)
        => [.. (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [approval.UserId], FromUtc = approval.PeriodStartUtc, ToUtc = approval.PeriodEndUtc }, cancellationToken))
            .Where(entry => string.Equals(entry.ApprovalId, approval.ItemId, StringComparison.Ordinal) && entry.EndUtc is not null)];

    private async Task<TimePostingResult> FailAsync(TimeApproval approval, string code, string error, CancellationToken cancellationToken)
    {
        _logger.LogWarning("The time approval '{ApprovalId}' could not be posted: {Code}", approval.ItemId, code);

        // Nothing of this posting was written: the approval stays approved with the reason, and is posted again later.
        approval.PostingError = error;
        await _approvals.UpdateAsync(approval, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return Failed(code, error);
    }

    private async Task NotifyAsync(Func<ITimeApprovalObserver, Task> notify)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await notify(observer);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A time approval observer failed after posting.");
            }
        }
    }

    private static TimePostingResult Failed(string code, string error)
        => new() { Code = code, Errors = [error] };

    // Work order labor: Work Orders bills it through its own billing (plan M13 D), so it is never posted here.
    internal static bool IsWorkOrder(TimeEntry entry)
        => string.Equals(entry.Source, TimeTrackerConstants.Sources.WorkOrder, StringComparison.Ordinal)
            || entry.SourceRef?.StartsWith(TimeTrackerConstants.Sources.WorkOrder + ":", StringComparison.Ordinal) == true;
}

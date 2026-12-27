using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The default <see cref="ITimeApprovalService"/>. Each command runs under a lock per person (the same period of a
/// person is never changed twice at once), re-reads the approval inside it, and tells observers after the save.
/// </summary>
internal sealed class TimeApprovalService : ITimeApprovalService
{
    // A day has at most 24 hours of a person's time (25 on the day clocks go back, which the day's own length allows).
    private const double MinutesInDay = 24 * 60;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly TimeApprovalStore _approvals;
    private readonly TimeEntryStore _entries;
    private readonly ITimeTrackerService _tracker;
    private readonly IApprovalService _approvalService;
    private readonly IApprovalRequestManager _requests;
    private readonly IStaffMemberManager _staff;
    private readonly IStaffTimeZoneResolver _timeZones;
    private readonly TimeStageBilling _billing;
    private readonly TimeApprovalSubmission _submission;
    private readonly TimeEntryLockBypass _bypass;
    private readonly IEnumerable<ITimeApprovalPeriodProvider> _periods;
    private readonly IEnumerable<ITimeApprovalObserver> _observers;
    private readonly IEnumerable<ITimeEntryPostingService> _posting;
    private readonly IDistributedLock _locks;
    private readonly ISiteService _siteService;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    // Whether the service runs inside the unit of work of an Approvals decision.
    private bool _inDecision;

    internal readonly IStringLocalizer S;

    public TimeApprovalService(
        TimeApprovalStore approvals,
        TimeEntryStore entries,
        ITimeTrackerService tracker,
        IApprovalService approvalService,
        IApprovalRequestManager requests,
        IStaffMemberManager staff,
        IStaffTimeZoneResolver timeZones,
        TimeStageBilling billing,
        TimeApprovalSubmission submission,
        TimeEntryLockBypass bypass,
        IEnumerable<ITimeApprovalPeriodProvider> periods,
        IEnumerable<ITimeApprovalObserver> observers,
        IEnumerable<ITimeEntryPostingService> posting,
        IDistributedLock locks,
        ISiteService siteService,
        ISession session,
        IClock clock,
        ILogger<TimeApprovalService> logger,
        IStringLocalizer<TimeApprovalService> stringLocalizer)
    {
        _siteService = siteService;
        _approvals = approvals;
        _entries = entries;
        _tracker = tracker;
        _approvalService = approvalService;
        _requests = requests;
        _staff = staff;
        _timeZones = timeZones;
        _billing = billing;
        _submission = submission;
        _bypass = bypass;
        _periods = periods;
        _observers = observers;
        _posting = posting;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<TimeApprovalWindow> GetPeriodAsync(string userId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var staff = string.IsNullOrEmpty(userId) ? null : await _staff.FindByUserIdAsync(userId, cancellationToken);

        return await PeriodOfAsync(userId, staff?.ItemId, date, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TimeApproval> FindAsync(string userId, DateOnly periodStart, CancellationToken cancellationToken = default)
        => _approvals.FindForPeriodAsync(userId, periodStart, cancellationToken);

    /// <inheritdoc/>
    public async Task<TimeApproval> FindByIdAsync(string approvalId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(approvalId) ? null : await _approvals.FindByIdAsync(approvalId, cancellationToken);

    /// <inheritdoc/>
    public async Task<TimeApprovalResult> SubmitAsync(string userId, DateOnly date, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.NotFound, S["Choose whose time it is."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + userId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.Busy, S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            var approval = await OpenAsync(userId, date, cancellationToken);

            if (!approval.IsEditable)
            {
                return approval.Status == TimeApprovalStatus.Submitted
                    ? TimeApprovalResult.Fail(TimeApprovalErrors.NotOpen, S["This period is submitted already."], approval)
                    : TimeApprovalResult.Fail(TimeApprovalErrors.AlreadyApproved, S["This period is approved already."], approval);
            }

            var entries = await EntriesOfAsync(approval, cancellationToken);

            if (entries.Any(entry => entry.IsOpen))
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.OpenEntries, S["Clock out first: time still running can't be submitted."], approval);
            }

            if (OverDay(entries, approval.TimeZoneId) is { } day)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.OverDay, S["{0} has more than 24 hours of time. Correct it before you submit.", day.ToString("D", CultureInfo.CurrentCulture)], approval);
            }

            var actorName = NameOf(actor);

            approval.UserName ??= (entries.Count > 0 ? entries[0].UserName : null) ?? (actor?.FindFirstValue(ClaimTypes.NameIdentifier) == userId ? actorName : null);
            approval.TotalMinutes = (int)Math.Round(entries.Sum(MinutesOf));
            approval.BillableMinutes = 0;

            foreach (var entry in entries)
            {
                if (await _billing.IsBillableAsync(entry.StageId, cancellationToken))
                {
                    approval.BillableMinutes += (int)Math.Round(MinutesOf(entry));
                }
            }

            // Approvals asks the type to fill the request (approvers from the approver sources) before it stores it.
            _submission.Approval = approval;
            _submission.Entries = entries;

            ApprovalResult requested;

            try
            {
                requested = await _approvalService.RequestAsync(new ApprovalSubmission
                {
                    SubjectKind = TimeTrackerConstants.ApprovalSubjectKind,
                    SubjectId = approval.ItemId,
                    SubjectUrl = "~/Admin/time/approvals/" + approval.ItemId,
                    SubjectUserIds = [userId],
                    SubjectStaffMemberId = approval.StaffMemberId,
                    Title = S["Time of {0}, {1} to {2}", approval.UserName ?? userId, approval.PeriodStart.ToString("d", CultureInfo.CurrentCulture), approval.PeriodEnd.ToString("d", CultureInfo.CurrentCulture)],
                    Amount = Math.Round(approval.TotalMinutes / 60m, 2),
                    SubjectVersion = Fingerprint(entries),
                }, actor, cancellationToken);
            }
            finally
            {
                _submission.Approval = null;
                _submission.Entries = [];
            }

            if (!requested.Succeeded)
            {
                return new TimeApprovalResult { Approval = approval, Code = TimeApprovalErrors.RequestRefused, Errors = [.. requested.Errors] };
            }

            // Approvals committed the request, which lets go of the approval read before: a period submitted again (after a
            // recall or a rejection) is read again, or saving it would store a second copy. The totals counted above stay.
            if (await _approvals.FindByIdAsync(approval.ItemId, cancellationToken) is { } stored && !ReferenceEquals(stored, approval))
            {
                stored.UserName = approval.UserName;
                stored.TotalMinutes = approval.TotalMinutes;
                stored.BillableMinutes = approval.BillableMinutes;
                approval = stored;
            }

            approval.Status = TimeApprovalStatus.Submitted;
            approval.ApprovalRequestId = requested.Request.ItemId;
            approval.SubmittedUtc = _clock.UtcNow;
            approval.SubmittedBy = actorName;
            approval.DecisionNote = null;
            approval.History.Add(Change(TimeApprovalActions.Submitted, actorName, null));

            // Approvals committed the request, which lets go of the entries read before: read them again to change them.
            entries = await EntriesOfAsync(approval, cancellationToken);

            await StampAsync(entries, approval.ItemId, TimeEntryApprovalState.Submitted, cancellationToken);
            await SaveAsync(approval, cancellationToken);
            await NotifyAsync(TimeApprovalActions.Submitted, approval, actorName, cancellationToken);

            // A policy that needs nobody approves at once.
            if (requested.Request.Status == ApprovalStatus.Approved && approval.Status == TimeApprovalStatus.Submitted)
            {
                return await ApproveLockedAsync(await _approvals.FindByIdAsync(approval.ItemId, cancellationToken), TimeApprovalSources.Approvals, actorName, null, cancellationToken);
            }

            return new TimeApprovalResult { Approval = approval };
        }
    }

    /// <inheritdoc/>
    public async Task<TimeApprovalResult> RecallAsync(string approvalId, string actor, string reason, CancellationToken cancellationToken = default)
    {
        if (await FindByIdAsync(approvalId, cancellationToken) is not { } found)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + found.UserId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.Busy, S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            var approval = await _approvals.FindByIdAsync(approvalId, cancellationToken);

            if (!approval.IsLocked)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.NotApproved, S["This period isn't submitted or approved, so there is nothing to recall."], approval);
            }

            var entries = await EntriesOfAsync(approval, cancellationToken);
            var wasSubmitted = approval.Status == TimeApprovalStatus.Submitted;

            // Unapproved time is not unbilled work: the items of an approved period go, unless one is invoiced.
            if (!wasSubmitted)
            {
                foreach (var posting in _posting)
                {
                    if (await posting.WithdrawAsync(approval, entries, cancellationToken) is { } refused)
                    {
                        return TimeApprovalResult.Fail(TimeApprovalErrors.AlreadyInvoiced, refused, approval);
                    }
                }
            }

            approval.Status = TimeApprovalStatus.Open;
            approval.PostedUtc = null;
            approval.PostingError = null;
            approval.History.Add(Change(TimeApprovalActions.Recalled, actor, reason));

            await StampAsync(entries, null, TimeEntryApprovalState.Open, cancellationToken);
            await SaveAsync(approval, cancellationToken);

            // A request still waiting is withdrawn; its type handler finds the period open already.
            if (wasSubmitted && await _requests.FindByIdAsync(approval.ApprovalRequestId, cancellationToken) is { Status: ApprovalStatus.Pending } request)
            {
                await _approvalService.CancelAsync(request, string.IsNullOrWhiteSpace(reason) ? S["Recalled by {0}.", actor ?? string.Empty] : reason, cancellationToken);
            }

            await NotifyAsync(TimeApprovalActions.Recalled, approval, actor, cancellationToken);

            return new TimeApprovalResult { Approval = approval };
        }
    }

    /// <inheritdoc/>
    public async Task<TimeApprovalResult> ApproveAsync(string approvalId, string actor, string note, CancellationToken cancellationToken = default)
    {
        if (await FindByIdAsync(approvalId, cancellationToken) is not { } found)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + found.UserId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.Busy, S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            var approval = await _approvals.FindByIdAsync(approvalId, cancellationToken);

            if (approval.Status is TimeApprovalStatus.Approved or TimeApprovalStatus.Posted)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.AlreadyApproved, S["This period is approved already."], approval);
            }

            if (approval.Status != TimeApprovalStatus.Submitted)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.NotOpen, S["Only a submitted period can be approved."], approval);
            }

            return await ApproveLockedAsync(approval, TimeApprovalSources.Approvals, actor, note, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task<TimeApprovalResult> RejectAsync(string approvalId, string actor, string note, CancellationToken cancellationToken = default)
    {
        if (await FindByIdAsync(approvalId, cancellationToken) is not { } found)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + found.UserId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.Busy, S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            var approval = await _approvals.FindByIdAsync(approvalId, cancellationToken);

            if (approval.Status != TimeApprovalStatus.Submitted)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.NotOpen, S["Only a submitted period can be sent back."], approval);
            }

            return await RejectLockedAsync(approval, actor, note, cancellationToken);
        }
    }

    /// <summary>
    /// Follows the Approvals request of a submitted period once it is closed: approved, rejected or withdrawn. Called by
    /// the approval type's handler inside the unit of work of the decision, so nothing is saved here (the decision's
    /// commit saves it) and posting runs after that commit.
    /// </summary>
    /// <param name="request">The closed request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task RequestClosedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A period recalled or approved elsewhere since is no longer waiting for this request.
        if (await _approvals.FindByIdAsync(request.SubjectId, cancellationToken) is not { Status: TimeApprovalStatus.Submitted } approval
            || !string.Equals(approval.ApprovalRequestId, request.ItemId, StringComparison.Ordinal))
        {
            return;
        }

        var decision = request.Decisions.LastOrDefault();

        _inDecision = true;

        try
        {
            switch (request.Status)
            {
                case ApprovalStatus.Approved:
                    await ApproveLockedAsync(approval, TimeApprovalSources.Approvals, decision?.UserName, decision?.Note, cancellationToken);
                    break;

                case ApprovalStatus.Rejected:
                    await RejectLockedAsync(approval, decision?.UserName, decision?.Note, cancellationToken);
                    break;

                case ApprovalStatus.Canceled:
                    var entries = await EntriesOfAsync(approval, cancellationToken);

                    approval.Status = TimeApprovalStatus.Open;
                    approval.History.Add(Change(TimeApprovalActions.Recalled, request.RequesterName, null));
                    await StampAsync(entries, null, TimeEntryApprovalState.Open, cancellationToken);
                    await SaveAsync(approval, cancellationToken);
                    await NotifyAsync(TimeApprovalActions.Recalled, approval, request.RequesterName, cancellationToken);
                    break;
            }
        }
        finally
        {
            _inDecision = false;
        }
    }

    private async Task<TimeApprovalResult> RejectLockedAsync(TimeApproval approval, string actor, string note, CancellationToken cancellationToken)
    {
        var entries = await EntriesOfAsync(approval, cancellationToken);

        approval.Status = TimeApprovalStatus.Rejected;
        approval.DecidedUtc = _clock.UtcNow;
        approval.DecidedBy = actor;
        approval.DecisionNote = note;
        approval.History.Add(Change(TimeApprovalActions.Rejected, actor, note));

        await StampAsync(entries, null, TimeEntryApprovalState.Open, cancellationToken);
        await SaveAsync(approval, cancellationToken);
        await NotifyAsync(TimeApprovalActions.Rejected, approval, actor, cancellationToken);

        return new TimeApprovalResult { Approval = approval };
    }

    /// <inheritdoc/>
    public async Task<TimeApprovalResult> ApprovePeriodAsync(string userId, DateOnly periodStart, DateOnly periodEnd, string source, string actor, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.NotFound, S["Choose whose time it is."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + userId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeApprovalResult.Fail(TimeApprovalErrors.Busy, S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            // One approval per person and period: the period approved elsewhere is the one approved here.
            var approval = await _approvals.FindForPeriodAsync(userId, periodStart, cancellationToken)
                ?? await NewAsync(userId, new TimeApprovalWindow(periodStart, periodEnd), cancellationToken);

            if (approval.Status is TimeApprovalStatus.Approved or TimeApprovalStatus.Posted)
            {
                return new TimeApprovalResult { Approval = approval };
            }

            // A submitted period is decided by the approvers of its request, through every stage of its policy.
            if (approval.Status == TimeApprovalStatus.Submitted
                && !string.IsNullOrEmpty(approval.ApprovalRequestId)
                && await _requests.FindByIdAsync(approval.ApprovalRequestId, cancellationToken) is not null)
            {
                return TimeApprovalResult.Fail(TimeApprovalErrors.RequestPending, S["This period waits for its approval request, so the request's approvers decide it."], approval);
            }

            var entries = await EntriesOfAsync(approval, cancellationToken);

            approval.UserName ??= (entries.Count > 0 ? entries[0].UserName : null);
            approval.TotalMinutes = (int)Math.Round(entries.Where(entry => !entry.IsOpen).Sum(MinutesOf));
            approval.SubmittedUtc ??= _clock.UtcNow;
            approval.SubmittedBy ??= actor;

            return await ApproveLockedAsync(approval, source, actor, null, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task<TimeTrackerResult> ReverseAsync(TimeEntryReversal reversal, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reversal);

        if (string.IsNullOrWhiteSpace(reversal.Reason))
        {
            return TimeTrackerResult.Fail(S["Say why the approved time is corrected."]);
        }

        if (await _tracker.FindAsync(reversal.EntryId, cancellationToken) is not { } entry)
        {
            return TimeTrackerResult.Fail(S["The entry doesn't exist."]);
        }

        // Approved time is corrected by a second person: nobody reverses their own approved and billed time.
        if (actor?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } actorId && string.Equals(actorId, entry.UserId, StringComparison.Ordinal))
        {
            return TimeTrackerResult.Fail(S["Your own approved time is corrected by someone else, such as your manager."]);
        }

        if (await FindByIdAsync(entry.ApprovalId, cancellationToken) is not { Status: TimeApprovalStatus.Approved or TimeApprovalStatus.Posted } found)
        {
            return TimeTrackerResult.Fail(S["Only approved time is corrected by a reversal; change other time on the 'Time entries' page."]);
        }

        if (reversal.StartUtc < found.PeriodStartUtc || reversal.StartUtc >= found.PeriodEndUtc)
        {
            return TimeTrackerResult.Fail(S["A correction stays in its period: the time must start between {0} and {1}.", found.PeriodStart.ToString("d", CultureInfo.CurrentCulture), found.PeriodEnd.ToString("d", CultureInfo.CurrentCulture)]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(TimeTrackerConstants.ApprovalLockPrefix + found.UserId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return TimeTrackerResult.Fail(S["Someone else is changing this time. Try again."]);
        }

        await using (locker)
        {
            var actorName = NameOf(actor);
            var reason = S["Reversal: {0}", reversal.Reason.Trim()].Value;
            TimeTrackerResult result;

            using (_bypass.Allow(entry.UserId))
            {
                result = await _tracker.UpdateAsync(entry.ItemId, reversal.StageId ?? entry.StageId, reversal.StartUtc, reversal.EndUtc ?? entry.EndUtc, reversal.Note, actorName, reason, cancellationToken);

                if (result.Succeeded && !string.Equals(result.Entry.WorkRoleId, reversal.WorkRoleId, StringComparison.Ordinal) && reversal.WorkRoleId is not null)
                {
                    result = await _tracker.SetWorkRoleAsync(entry.ItemId, reversal.WorkRoleId, actorName, reason, cancellationToken);
                }
            }

            if (!result.Succeeded)
            {
                return result;
            }

            // Read after the time tracker's save, which lets go of what was read before it.
            var approval = await _approvals.FindByIdAsync(found.ItemId, cancellationToken);

            approval.History.Add(Change(TimeApprovalActions.Reversed, actorName, reversal.Reason.Trim()));
            await SaveAsync(approval, cancellationToken);
            await NotifyAsync(TimeApprovalActions.Reversed, approval, actorName, cancellationToken);

            // The billing of a posted period follows the correction; invoiced items stay and a difference is added.
            if (approval.Status == TimeApprovalStatus.Posted)
            {
                await PostAsync(approval, cancellationToken);
            }

            return new TimeTrackerResult { Entry = await _tracker.FindAsync(entry.ItemId, cancellationToken) };
        }
    }

    // Approves a period inside its lock: stamps its time, saves, and posts it.
    private async Task<TimeApprovalResult> ApproveLockedAsync(TimeApproval approval, string source, string actor, string note, CancellationToken cancellationToken)
    {
        var entries = await EntriesOfAsync(approval, cancellationToken);

        approval.Status = TimeApprovalStatus.Approved;
        approval.ApprovedThrough = source;
        approval.DecidedUtc = _clock.UtcNow;
        approval.DecidedBy = actor;
        approval.DecisionNote = note;
        approval.History.Add(Change(TimeApprovalActions.Approved, actor, note));

        await StampAsync(entries, approval.ItemId, TimeEntryApprovalState.Approved, cancellationToken);
        await SaveAsync(approval, cancellationToken);
        await NotifyAsync(TimeApprovalActions.Approved, approval, actor, cancellationToken);

        // Inside a decision, the period is posted once the decision is committed, in a scope of its own.
        if (_inDecision)
        {
            var approvalId = approval.ItemId;

            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<ITimeApprovalService>() is TimeApprovalService service
                ? service.PostAsync(approvalId, CancellationToken.None)
                : Task.CompletedTask);
        }
        else
        {
            await PostAsync(approval, cancellationToken);
        }

        return new TimeApprovalResult { Approval = approval };
    }

    /// <summary>
    /// Posts an approved period by its id, such as after the decision that approved it was committed, or again from the
    /// background task when it failed.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task PostAsync(string approvalId, CancellationToken cancellationToken)
    {
        if (await _approvals.FindByIdAsync(approvalId, cancellationToken) is { Status: TimeApprovalStatus.Approved or TimeApprovalStatus.Posted } approval)
        {
            await PostAsync(approval, cancellationToken);
        }
    }

    // Posts an approved period; a failure leaves it approved and unposted, and the background task tries again.
    private async Task PostAsync(TimeApproval approval, CancellationToken cancellationToken)
    {
        foreach (var posting in _posting)
        {
            try
            {
                var posted = await posting.PostAsync(approval.ItemId, cancellationToken);

                if (!posted.Succeeded)
                {
                    _logger.LogWarning("The time approval '{ApprovalId}' was approved but not posted: {Code}", approval.ItemId, posted.Code);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The time approval '{ApprovalId}' was approved but could not be posted; it is tried again later.", approval.ItemId);

                if (await _approvals.FindByIdAsync(approval.ItemId, cancellationToken) is { } stored)
                {
                    stored.PostingError = S["Posting failed; it is tried again later."];
                    await SaveAsync(stored, cancellationToken);
                }
            }
        }
    }

    /// <summary>
    /// Gets the approval of the period a day belongs to: the stored one, or a new one, not stored, when the period was
    /// never submitted. My Week shows it.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="date">A day of the period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval.</returns>
    internal Task<TimeApproval> GetOrNewAsync(string userId, DateOnly date, CancellationToken cancellationToken)
        => OpenAsync(userId, date, cancellationToken);

    // The approval of the period a day belongs to; a new one, not stored yet, when the period was never submitted.
    private async Task<TimeApproval> OpenAsync(string userId, DateOnly date, CancellationToken cancellationToken)
    {
        var staff = await _staff.FindByUserIdAsync(userId, cancellationToken);
        var period = await PeriodOfAsync(userId, staff?.ItemId, date, cancellationToken);

        return await _approvals.FindForPeriodAsync(userId, period.Start, cancellationToken)
            ?? await NewAsync(userId, period, cancellationToken);
    }

    private async Task<TimeApproval> NewAsync(string userId, TimeApprovalWindow period, CancellationToken cancellationToken)
    {
        var staff = await _staff.FindByUserIdAsync(userId, cancellationToken);
        var timeZoneId = staff is null ? null : await _timeZones.GetTimeZoneIdAsync(staff, cancellationToken);

        // Without a staff record, the site's time zone.
        if (string.IsNullOrEmpty(timeZoneId))
        {
            timeZoneId = (await _siteService.GetSiteSettingsAsync())?.TimeZoneId;
        }

        return new TimeApproval
        {
            ItemId = CrestApps.Core.UniqueId.GenerateId(),
            UserId = userId,
            UserName = staff?.DisplayName,
            StaffMemberId = staff?.ItemId,
            PeriodStart = period.Start,
            PeriodEnd = period.End,
            TimeZoneId = timeZoneId,
            PeriodStartUtc = TimeApprovalDays.StartUtc(period.Start, timeZoneId),
            PeriodEndUtc = TimeApprovalDays.StartUtc(period.End.AddDays(1), timeZoneId),
            Status = TimeApprovalStatus.Open,
            CreatedUtc = _clock.UtcNow,
        };
    }

    private async Task<TimeApprovalWindow> PeriodOfAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken)
    {
        foreach (var provider in _periods.OrderBy(provider => provider.Order))
        {
            if (await provider.GetPeriodAsync(userId, staffMemberId, date, cancellationToken) is { } period && period.End >= period.Start)
            {
                return period;
            }
        }

        var monday = TimeApprovalDays.MondayOf(date);

        return new TimeApprovalWindow(monday, monday.AddDays(6));
    }

    // The period's time: the entries of the person that start in it.
    private async Task<IReadOnlyList<TimeEntry>> EntriesOfAsync(TimeApproval approval, CancellationToken cancellationToken)
        => [.. (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [approval.UserId], FromUtc = approval.PeriodStartUtc, ToUtc = approval.PeriodEndUtc }, cancellationToken))
            .Where(entry => entry.StartUtc >= approval.PeriodStartUtc && entry.StartUtc < approval.PeriodEndUtc)];

    private async Task StampAsync(IReadOnlyList<TimeEntry> entries, string approvalId, TimeEntryApprovalState state, CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            if (entry.ApprovalState == state && string.Equals(entry.ApprovalId, approvalId, StringComparison.Ordinal))
            {
                continue;
            }

            entry.ApprovalId = approvalId;
            entry.ApprovalState = state;
            await _entries.UpdateAsync(entry, cancellationToken);
        }
    }

    // Saves inside the command's lock; inside a decision, the decision's commit saves it.
    private async Task SaveAsync(TimeApproval approval, CancellationToken cancellationToken)
    {
        approval.ModifiedUtc = _clock.UtcNow;

        if (await _approvals.FindByIdAsync(approval.ItemId, cancellationToken) is null)
        {
            await _approvals.CreateAsync(approval, cancellationToken);
        }
        else
        {
            await _approvals.UpdateAsync(approval, cancellationToken);
        }

        if (!_inDecision)
        {
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task NotifyAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await observer.OnChangedAsync(action, approval, actor, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A time approval observer failed on {Action}.", action);
            }
        }
    }

    private TimeApprovalChange Change(string action, string actor, string note)
        => new() { Utc = _clock.UtcNow, By = actor, Action = action, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() };

    // The first local day with more than 24 hours of time, or the day of an entry longer than 24 hours.
    private static DateOnly? OverDay(IReadOnlyList<TimeEntry> entries, string timeZoneId)
    {
        var byDay = new Dictionary<DateOnly, double>();

        foreach (var entry in entries.Where(entry => entry.EndUtc is not null))
        {
            if (MinutesOf(entry) > MinutesInDay)
            {
                return TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId);
            }

            foreach (var (day, minutes) in TimeApprovalDays.MinutesByDay(entry.StartUtc, entry.EndUtc.Value, timeZoneId))
            {
                byDay[day] = byDay.GetValueOrDefault(day) + minutes;
            }
        }

        foreach (var (day, minutes) in byDay.OrderBy(pair => pair.Key))
        {
            var length = (TimeApprovalDays.StartUtc(day.AddDays(1), timeZoneId) - TimeApprovalDays.StartUtc(day, timeZoneId)).TotalMinutes;

            if (minutes > Math.Max(MinutesInDay, length))
            {
                return day;
            }
        }

        return null;
    }

    private static double MinutesOf(TimeEntry entry)
        => entry.EndUtc is { } end ? (end - entry.StartUtc).TotalMinutes : 0;

    // A fingerprint of the period's time, so a request about time that changed since is replaced.
    private static string Fingerprint(IReadOnlyList<TimeEntry> entries)
    {
        var text = string.Join(';', entries.OrderBy(entry => entry.ItemId, StringComparer.Ordinal).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.ItemId}:{entry.StageId}:{entry.StartUtc.Ticks}:{entry.EndUtc?.Ticks}")));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private static string NameOf(ClaimsPrincipal user)
        => user?.Identity?.Name ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
}

using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Locks the time of a submitted, approved or posted period (plan M13 rule 1): it is recalled, or corrected by a
/// reversal. A reversal lifts the lock for its own change only (<see cref="TimeEntryLockBypass"/>).
/// </summary>
internal sealed class TimeApprovalEntryLock : ITimeEntryLock
{
    private readonly TimeApprovalStore _approvals;
    private readonly TimeEntryLockBypass _bypass;

    internal readonly IStringLocalizer S;

    public TimeApprovalEntryLock(TimeApprovalStore approvals, TimeEntryLockBypass bypass, IStringLocalizer<TimeApprovalEntryLock> stringLocalizer)
    {
        _approvals = approvals;
        _bypass = bypass;
        S = stringLocalizer;
    }

    public async Task<string> FindLockAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        if (_bypass.Allows(userId) || await _approvals.FindLockedAsync(userId, startUtc, endUtc, cancellationToken) is not { } locked)
        {
            return null;
        }

        return locked.Status == nameof(TimeApprovalStatus.Submitted)
            ? S["This time is in a period that is submitted for approval. Recall the period to change it."]
            : S["This time is in a period that is approved. Correct it by a reversal on the 'Time entries' page."];
    }
}

/// <summary>
/// Lifts the lock of approved time for one person while a reversal changes it, within the request's scope.
/// </summary>
internal sealed class TimeEntryLockBypass
{
    private readonly HashSet<string> _users = new(StringComparer.Ordinal);

    /// <summary>
    /// Lifts the lock of a person's time until the returned scope is disposed.
    /// </summary>
    public IDisposable Allow(string userId)
    {
        _users.Add(userId);

        return new Scope(this, userId);
    }

    /// <summary>
    /// Gets whether a person's time may change while it is locked.
    /// </summary>
    public bool Allows(string userId)
        => !string.IsNullOrEmpty(userId) && _users.Contains(userId);

    private sealed class Scope : IDisposable
    {
        private readonly TimeEntryLockBypass _owner;
        private readonly string _userId;

        public Scope(TimeEntryLockBypass owner, string userId)
        {
            _owner = owner;
            _userId = userId;
        }

        public void Dispose()
            => _owner._users.Remove(_userId);
    }
}

/// <summary>
/// The approval being submitted and its time, while Approvals asks the approval type to fill the request; the approver
/// sources read it.
/// </summary>
internal sealed class TimeApprovalSubmission
{
    /// <summary>
    /// Gets or sets the approval being submitted.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets its time.
    /// </summary>
    public IReadOnlyList<TimeEntry> Entries { get; set; } = [];
}

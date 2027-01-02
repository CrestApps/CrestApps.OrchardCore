using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Finds the approval period a person's day belongs to, and makes the approval of a period that was never submitted.
/// </summary>
internal sealed class TimeApprovalPeriods
{
    private readonly TimeApprovalStore _approvals;
    private readonly IStaffMemberManager _staff;
    private readonly IStaffTimeZoneResolver _timeZones;
    private readonly IEnumerable<ITimeApprovalPeriodProvider> _periods;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalPeriods"/> class.
    /// </summary>
    public TimeApprovalPeriods(
        TimeApprovalStore approvals,
        IStaffMemberManager staff,
        IStaffTimeZoneResolver timeZones,
        IEnumerable<ITimeApprovalPeriodProvider> periods,
        ISiteService siteService,
        IClock clock)
    {
        _approvals = approvals;
        _staff = staff;
        _timeZones = timeZones;
        _periods = periods;
        _siteService = siteService;
        _clock = clock;
    }

    /// <summary>
    /// Gets the period a day belongs to: of the first provider that knows one, else the week from Monday.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="date">A day of the period.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The period.</returns>
    public async Task<TimeApprovalWindow> GetAsync(string userId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var staff = string.IsNullOrEmpty(userId) ? null : await _staff.FindByUserIdAsync(userId, cancellationToken);

        return await PeriodOfAsync(userId, staff?.ItemId, date, cancellationToken);
    }

    /// <summary>
    /// Gets the approval of the period a day belongs to: the stored one, or a new one, not stored, when the period was
    /// never submitted.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="date">A day of the period.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The approval.</returns>
    public async Task<TimeApproval> GetOrNewAsync(string userId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var staff = await _staff.FindByUserIdAsync(userId, cancellationToken);
        var period = await PeriodOfAsync(userId, staff?.ItemId, date, cancellationToken);

        return await _approvals.FindForPeriodAsync(userId, period.Start, period.End, cancellationToken)
            ?? await NewAsync(userId, period, cancellationToken);
    }

    /// <summary>
    /// Makes the approval of a period, not stored yet, in the time zone of the person, else of the site.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="period">The period.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The approval.</returns>
    public async Task<TimeApproval> NewAsync(string userId, TimeApprovalWindow period, CancellationToken cancellationToken = default)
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
}

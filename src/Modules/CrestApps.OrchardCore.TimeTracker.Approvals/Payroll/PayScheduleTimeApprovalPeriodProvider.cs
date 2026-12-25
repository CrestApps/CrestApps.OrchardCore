using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// Gives a person with a pay profile the pay period of their pay schedule as their approval period (plan M13).
/// </summary>
internal sealed class PayScheduleTimeApprovalPeriodProvider : ITimeApprovalPeriodProvider
{
    private readonly IPayProfileManager _profiles;
    private readonly IPayScheduleManager _schedules;

    public PayScheduleTimeApprovalPeriodProvider(IPayProfileManager profiles, IPayScheduleManager schedules)
    {
        _profiles = profiles;
        _schedules = schedules;
    }

    public int Order => 0;

    public async Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(staffMemberId))
        {
            return null;
        }

        foreach (var profile in await _profiles.ListByStaffMemberAsync(staffMemberId, cancellationToken))
        {
            if (!string.IsNullOrEmpty(profile.PayScheduleId)
                && await _schedules.FindByIdAsync(profile.PayScheduleId, cancellationToken) is { Enabled: true } schedule)
            {
                var (start, end) = schedule.PeriodOn(date);

                return new TimeApprovalWindow(start, end);
            }
        }

        return null;
    }
}

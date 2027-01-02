using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.Services;

/// <summary>
/// The site's default approval period from <b>Settings &gt; Professional services</b>, for people without a pay schedule: the periods of a
/// <see cref="PaySchedule"/> of the chosen frequency.
/// </summary>
internal sealed class ProfessionalServicesTimeApprovalPeriodProvider : ITimeApprovalPeriodProvider
{
    // The Monday every two-week period counts from. Approvals are found by their period's first day, so it never changes.
    private static readonly DateOnly _anchorDate = new(2026, 1, 5);

    private readonly ISiteService _siteService;

    public ProfessionalServicesTimeApprovalPeriodProvider(ISiteService siteService)
    {
        _siteService = siteService;
    }

    // After a person's own pay schedule.
    public int Order => 100;

    public async Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<ProfessionalServicesSettings>();

        if (settings is null || settings.TimeApprovalPeriod == PayFrequency.Weekly)
        {
            // Weekly is the time approval's own default.
            return null;
        }

        var schedule = new PaySchedule
        {
            Frequency = settings.TimeApprovalPeriod,
            AnchorDate = _anchorDate,
        };
        var (start, end) = schedule.PeriodOn(date);

        return new TimeApprovalWindow(start, end);
    }
}

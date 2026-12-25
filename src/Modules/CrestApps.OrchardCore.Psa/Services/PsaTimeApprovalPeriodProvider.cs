using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.Services;

/// <summary>
/// The site's default approval period from <b>Settings &gt; PSA</b>, for people without a pay schedule: weekly (Monday to
/// Sunday), every two weeks (from Monday 5 January 2026), twice a month (the 1st to the 15th, the 16th to the end) or
/// monthly.
/// </summary>
internal sealed class PsaTimeApprovalPeriodProvider : ITimeApprovalPeriodProvider
{
    // The Monday every two-week period counts from.
    private static readonly DateOnly _biweeklyAnchor = new(2026, 1, 5);

    private readonly ISiteService _siteService;

    public PsaTimeApprovalPeriodProvider(ISiteService siteService)
    {
        _siteService = siteService;
    }

    // After a person's own pay schedule.
    public int Order => 100;

    public async Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<PsaSettings>();

        return settings?.TimeApprovalPeriod switch
        {
            TimeApprovalPeriod.Biweekly => Biweekly(date),
            TimeApprovalPeriod.SemiMonthly => date.Day <= 15
                ? new TimeApprovalWindow(new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, 15))
                : new TimeApprovalWindow(new DateOnly(date.Year, date.Month, 16), new DateOnly(date.Year, date.Month, 1).AddMonths(1).AddDays(-1)),
            TimeApprovalPeriod.Monthly => new TimeApprovalWindow(new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, 1).AddMonths(1).AddDays(-1)),

            // Weekly is the time approval's own default.
            _ => null,
        };
    }

    private static TimeApprovalWindow Biweekly(DateOnly date)
    {
        var index = (int)Math.Floor((date.DayNumber - _biweeklyAnchor.DayNumber) / 14d);
        var start = _biweeklyAnchor.AddDays(index * 14);

        return new TimeApprovalWindow(start, start.AddDays(13));
    }
}

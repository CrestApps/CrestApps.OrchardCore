using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Limits;

/// <summary>
/// Counts the people who learn in the calendar month, in the site's time zone.
/// </summary>
internal sealed class LearnerUsageMeter : ISiteUsageMeter
{
    private readonly ActiveLearnerCounter _counter;
    private readonly SiteCalendar _calendar;

    internal readonly IStringLocalizer S;

    public LearnerUsageMeter(ActiveLearnerCounter counter, SiteCalendar calendar, IStringLocalizer<LearnerUsageMeter> stringLocalizer)
    {
        _counter = counter;
        _calendar = calendar;
        S = stringLocalizer;
    }

    public string Kind
        => LearningLimitKinds.Learners;

    public LocalizedString DisplayName
        => S["Learners this month"];

    public LocalizedString Description
        => S["People who learned something in this calendar month. At the limit, nobody new can enroll until the next month. People who are enrolled or have paid go on."];

    public async Task<long> MeasureAsync(CancellationToken cancellationToken = default)
        => await _counter.CountSinceAsync(await GetMonthStartUtcAsync(), cancellationToken);

    /// <summary>
    /// Whether the count holds a person already, so enrolling them adds nobody.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsCountedAsync(string userId, CancellationToken cancellationToken)
        => await _counter.WasActiveSinceAsync(userId, await GetMonthStartUtcAsync(), cancellationToken);

    private async Task<DateTime> GetMonthStartUtcAsync()
    {
        var today = await _calendar.GetTodayAsync();

        return await _calendar.GetStartOfDayUtcAsync(new DateOnly(today.Year, today.Month, 1));
    }
}

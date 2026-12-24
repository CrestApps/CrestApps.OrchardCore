using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Tells which day it was where the site is.
/// </summary>
internal static class ProposalDays
{
    public static async Task<DateOnly> OfAsync(ISiteService siteService, IClock clock, DateTime utc)
        => DateOnly.FromDateTime(CalendarTime.ToLocal(DateTime.SpecifyKind(utc, DateTimeKind.Utc), await SiteDates.GetTimeZoneIdAsync(siteService, clock)));
}

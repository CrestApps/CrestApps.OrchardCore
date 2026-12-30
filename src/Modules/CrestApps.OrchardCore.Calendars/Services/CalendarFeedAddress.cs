using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Models;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Calendars.Services;

/// <summary>
/// The private subscription address of a calendar: a random token in the address, which anyone holding it can read the
/// calendar with. Making a new one stops the old one at once. Only the token's hash, and the token protected with the
/// tenant's data protection keys, are stored.
/// </summary>
internal static class CalendarFeedAddress
{
    /// <summary>
    /// Makes a new subscription address for a calendar, or removes it. The caller saves the calendar.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="remove">Whether to remove the address instead of making a new one.</param>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    public static void Reset(Calendar calendar, bool remove, IDataProtectionProvider dataProtectionProvider)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        if (remove)
        {
            CalendarFeedTokens.Remove(calendar);
        }
        else
        {
            CalendarFeedTokens.Issue(calendar, dataProtectionProvider);
        }
    }
}

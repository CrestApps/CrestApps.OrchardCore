using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Models;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars.Services;

/// <summary>
/// The private subscription address of a calendar: a random token in the address, which anyone holding it can read the
/// calendar with. Making a new one stops the old one at once. Only the token's hash, and the token protected with the
/// tenant's data protection keys, are stored.
/// </summary>
internal static class CalendarFeedAddress
{
    /// <summary>
    /// Makes a new subscription address for a calendar, or removes it. <see cref="SaveAsync"/> saves the calendar.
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

    /// <summary>
    /// Saves a calendar whose subscription address was made or removed by <see cref="Reset"/>. A new address needs a calendar
    /// that passes its validation. A removed one doesn't: it is taken away whatever else the calendar needs, such as the feature
    /// that adds its type. The calendar is then written to the store directly, and the <see cref="ICalendarHandler"/>s aren't
    /// called.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="removed">Whether the address was removed instead of made.</param>
    /// <param name="actor">The id of the user who changes the address.</param>
    /// <param name="calendarService">The calendar service.</param>
    /// <param name="calendarStore">The calendar store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The saved calendar, or why it was not saved.</returns>
    public static async Task<CalendarResult<Calendar>> SaveAsync(
        Calendar calendar,
        bool removed,
        string actor,
        ICalendarService calendarService,
        ICalendarStore calendarStore,
        IClock clock,
        CancellationToken cancellationToken = default)
    {
        var result = await calendarService.UpdateAsync(calendar, new CalendarChangeOptions { Actor = actor }, cancellationToken);

        if (result.Succeeded || !removed)
        {
            return result;
        }

        calendar.ModifiedUtc = clock.UtcNow;

        await calendarStore.UpdateAsync(calendar, cancellationToken);

        return CalendarResult<Calendar>.Success(calendar);
    }
}

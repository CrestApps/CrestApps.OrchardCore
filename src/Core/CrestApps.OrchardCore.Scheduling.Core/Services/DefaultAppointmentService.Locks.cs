using System.Globalization;
using System.Security.Cryptography;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Scheduling.Core.Services;

// The locks a booking is made under: its resources, their calendars and its customer.
public sealed partial class DefaultAppointmentService
{
    private static IEnumerable<string> ResourceLockKeys(IEnumerable<string> resourceIds)
    {
        return resourceIds.Select(id => "SCHEDULING_RESOURCE_" + id);
    }

    // The resources' calendars are locked too, under the name the calendar event manager uses, so an event added to a
    // linked calendar such as a room can't take the time while it is being booked here, and the other way around. So are
    // the calendars above and below them, such as the ground a field is part of, whose bookings limit theirs.
    private async Task<IEnumerable<string>> CalendarLockKeysAsync(List<string> resourceIds)
    {
        if (resourceIds.Count == 0)
        {
            return [];
        }

        var resources = await _resourceStore.GetAsync(resourceIds.Distinct(StringComparer.Ordinal));
        var calendarIds = resources
            .Select(resource => resource.CalendarId)
            .Where(calendarId => !string.IsNullOrEmpty(calendarId));

        return (await _calendarService.GetLinkedCalendarIdsAsync(calendarIds))
            .Select(CalendarLockKeys.Calendar)
            .ToList();
    }

    // Bookings are made under the calendar locks taken above, so the calendar's own overlap check runs on them without
    // taking the locks again; a calendar that limits overlapping events refuses a time already taken there.
    private static CalendarChangeOptions BookingOptions(string actor)
    {
        return new CalendarChangeOptions
        {
            Actor = actor ?? SchedulingConstants.EventSource,
            CalendarLocksHeld = true,
        };
    }

    private static IEnumerable<string> CustomerLockKeys(AppointmentType type, AppointmentRequest request)
    {
        foreach (var value in new[] { request.UserId, request.CustomerEmail, request.CustomerPhone })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                yield return "SCHEDULING_CUSTOMER_" + type.ItemId + "_" + value.Trim().ToLowerInvariant();
            }
        }
    }

    // Every key is taken in ordinal order, resources and customers alike, so two requests never wait on each other in a circle.
    private Task<ILocker> LockAsync(IEnumerable<string> keys)
    {
        return _distributedLock.LockAllAsync(keys, _lockTimeout, _lockExpiration);
    }

    private static async Task ReleaseAsync(ILocker locker)
    {
        if (locker is not null)
        {
            await locker.DisposeAsync();
        }
    }
}

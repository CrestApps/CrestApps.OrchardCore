using System.Text.Json;
using CrestApps.OrchardCore.Calendars.Endpoints;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Calendars.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars.Controllers;

/// <summary>
/// The calendar view: the viewer's calendars in a day, week, month or agenda view.
/// </summary>
public sealed class CalendarController : Controller
{
    private static readonly JsonSerializerOptions _jsonOptions = JsonSerializerOptions.Web;

    private readonly IAuthorizationService _authorizationService;
    private readonly ICalendarAccessService _accessService;
    private readonly ICalendarService _calendarService;
    private readonly ICalendarTypeManager _typeManager;
    private readonly IStringLocalizerFactory _localizerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accessService">The calendar access service.</param>
    /// <param name="calendarService">The calendar service.</param>
    /// <param name="typeManager">The calendar type manager.</param>
    /// <param name="localizerFactory">The localizer factory.</param>
    public CalendarController(
        IAuthorizationService authorizationService,
        ICalendarAccessService accessService,
        ICalendarService calendarService,
        ICalendarTypeManager typeManager,
        IStringLocalizerFactory localizerFactory)
    {
        _authorizationService = authorizationService;
        _accessService = accessService;
        _calendarService = calendarService;
        _typeManager = typeManager;
        _localizerFactory = localizerFactory;
    }

    /// <summary>
    /// Shows the calendar view.
    /// </summary>
    /// <param name="date">The day to show first, as yyyy-MM-dd.</param>
    /// <param name="view">The view to show first: day, week, month or agenda.</param>
    /// <param name="calendars">The calendars to show, comma separated; the viewer's own calendars when empty.</param>
    /// <param name="schedule">Whose schedule to show instead of calendars: <c>everyone</c>, <c>people</c>, or user ids separated by commas.</param>
    /// <param name="people">The users whose schedules to show when <paramref name="schedule"/> is <c>people</c>.</param>
    /// <param name="userLookup">The user lookup.</param>
    /// <returns>The page.</returns>
    [Admin("calendar", "CalendarView")]
    public async Task<IActionResult> Index(string date, string view, string calendars, string schedule, string[] people, [FromServices] CalendarUserLookup userLookup, [FromServices] ICalendarCategoryService categoryService, [FromServices] ILocalClock localClock)
    {
        if (!await _authorizationService.AuthorizeAsync(User, CalendarPermissions.AccessCalendars))
        {
            return Forbid();
        }

        // The schedule form sends "people" with the users picked; a link can name the users directly, separated by commas.
        var everyone = string.Equals(schedule, CalendarAdminEndpoints.EveryoneSchedule, StringComparison.OrdinalIgnoreCase);
        var userIds = everyone
            ? []
            : CalendarAdminEndpoints.ParseUserIds(string.Equals(schedule, "people", StringComparison.OrdinalIgnoreCase) ? string.Join(',', people ?? []) : schedule);

        foreach (var shown in everyone ? [CalendarSchedule.Everyone] : userIds.Select(id => new CalendarSchedule(id)))
        {
            if (!await _authorizationService.AuthorizeAsync(User, CalendarPermissions.ListCalendarEvents, shown))
            {
                return Forbid();
            }
        }

        var userId = CalendarUser.GetId(User);
        Calendar personal = null;

        if (!string.IsNullOrEmpty(userId) && _typeManager.FindType(CalendarsConstants.Types.Personal) is not null)
        {
            personal = await _calendarService.GetOrCreatePersonalCalendarAsync(userId, User.Identity?.Name);
        }

        var accessible = await _accessService.ListAccessibleAsync(User, CalendarAccessLevel.FreeBusy);
        var requested = (calendars ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        var model = new CalendarViewViewModel
        {
            CanCreateCalendars = await _authorizationService.AuthorizeAsync(User, CalendarPermissions.CreateCalendars),
            CanViewSchedules = await _authorizationService.AuthorizeAsync(User, CalendarPermissions.ListCalendarEvents, CalendarSchedule.Everyone),
            Categories = [.. await categoryService.ListAsync(userId, HttpContext.RequestAborted)],
        };

        if (everyone)
        {
            model.ScheduleMode = CalendarAdminEndpoints.EveryoneSchedule;
        }
        else if (userIds.Count > 0)
        {
            var picked = await userLookup.GetAsync(userIds);

            model.ScheduleMode = "people";
            model.ScheduleNames = userIds.Select(id => picked.FirstOrDefault(item => item.Value == id)?.Text ?? id).ToList();
            model.SchedulePeopleJson = JsonSerializer.Serialize(picked.Select(item => new { value = item.Value, text = item.Text }), _jsonOptions);
        }

        foreach (var access in accessible.Where(access => access.Calendar.Enabled || access.Level >= CalendarAccessLevel.Manage))
        {
            var type = _typeManager.FindType(access.Calendar.Type);
            var selected = requested.Count > 0
                ? requested.Contains(access.Calendar.ItemId)
                : access.Calendar.ItemId == personal?.ItemId || access.Level >= CalendarAccessLevel.Write;

            model.Calendars.Add(new CalendarViewCalendar
            {
                Id = access.Calendar.ItemId,
                Name = access.Calendar.Name,
                Color = access.Calendar.Color ?? type?.DefaultColor ?? "#1971c2",
                TypeName = type is null ? access.Calendar.Type : _localizerFactory.Localize(type.DisplayName).Value,
                TypeIcon = type?.Icon ?? "fa-solid fa-calendar",
                Writable = access.Calendar.Enabled && access.Level >= CalendarAccessLevel.Write,
                Selected = selected,
            });
        }

        // One calendar of a type that belongs to another page (the change calendar under Changes) is titled with its
        // name, and the breadcrumb leads back to that page.
        if (requested.Count == 1
            && model.Calendars.FirstOrDefault(calendar => requested.Contains(calendar.Id)) is { } only
            && accessible.FirstOrDefault(access => access.Calendar.ItemId == only.Id) is { } onlyAccess
            && _typeManager.FindType(onlyAccess.Calendar.Type) is { ParentPageName: not null, ParentPageRouteName: { Length: > 0 } } parentType)
        {
            model.Title = only.Name;
            model.ParentName = _localizerFactory.Localize(parentType.ParentPageName).Value;
            model.ParentUrl = Url.RouteUrl(parentType.ParentPageRouteName);
        }

        // The calendar is drawn in the user's time zone, so its times match the ones on forms and elsewhere on the site.
        var timeZone = await localClock.GetLocalTimeZoneAsync();
        var today = await localClock.GetLocalNowAsync();

        model.ConfigurationJson = JsonSerializer.Serialize(new
        {
            occurrencesUrl = Url.RouteUrl("CalendarsOccurrences"),
            moveUrl = Url.RouteUrl("CalendarsMoveOccurrence"),
            chooseUrl = Url.Action("Choose", "CalendarEvents", new { area = CalendarsConstants.Features.Calendars }),
            createUrl = Url.Action("Create", "CalendarEvents", new { area = CalendarsConstants.Features.Calendars }),
            initialDate = DateTime.TryParse(date, out var initial) ? initial.ToString("yyyy-MM-dd") : today.ToString("yyyy-MM-dd"),
            timeZone = timeZone.TimeZoneId,
            initialView = view switch
            {
                "day" => "timeGridDay",
                "month" => "dayGridMonth",
                "agenda" => "listWeek",
                _ => "timeGridWeek",
            },
            locale = System.Globalization.CultureInfo.CurrentUICulture.Name,
            schedule = everyone ? CalendarAdminEndpoints.EveryoneSchedule : userIds.Count > 0 ? string.Join(',', userIds) : null,
            writableCalendars = model.Calendars.Where(calendar => calendar.Writable).Select(calendar => calendar.Id),
        }, _jsonOptions);

        return View(model);
    }
}

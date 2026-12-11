using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Bookings.Calendar;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Bookings.AI;

/// <summary>
/// Puts every booking on the Bookings calendar now, as the Sync button of the bookings calendar does
/// (<see cref="BookingCalendarSync"/>), such as the bookings made before the Calendars feature was turned on. It needs
/// Manage bookings.
/// </summary>
internal sealed class SyncBookingCalendarTool : BookingsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "syncBookingCalendar";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds or updates the Bookings calendar event of every booking, held ones included, such as the bookings made before the Calendars feature was turned on, and says how many changed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var sync = services.GetService<BookingCalendarSync>();

        if (sync is null)
        {
            return "Nothing was synced: the Calendars feature is off, so there is no Bookings calendar.";
        }

        var changed = await sync.SyncAllAsync(cancellationToken);

        if (changed is null)
        {
            return "Nothing was synced: the Bookings calendar couldn't be created.";
        }

        return Json(new
        {
            changed = changed.Value,
            calendarPage = GetAdminPath(services, null, new { area = BookingsConstants.Feature, controller = "BookingsAdmin", action = "Calendar" }),
            note = $"{changed.Value} bookings were added to or updated on the Bookings calendar.",
        });
    }
}

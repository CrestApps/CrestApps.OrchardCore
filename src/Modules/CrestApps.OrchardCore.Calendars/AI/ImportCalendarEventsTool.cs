using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars.Core.ICalendar;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// Imports the events of an .ics file already in the media library into a calendar, as the calendar's Import page does:
/// an event imported before is updated instead of added again.
/// </summary>
internal sealed class ImportCalendarEventsTool : CalendarAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "importCalendarEvents";

    private const int MaxErrors = 10;

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "calendarId": { "type": "string", "description": "The ID of the calendar the events go into." },
        "mediaPath": { "type": "string", "description": "The path of the .ics file in the site's media library, for example calendars/holidays.ics. At most 10 MB." }
      },
      "required": ["calendarId", "mediaPath"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Imports the events of an .ics file already in the media library into a calendar. An event imported before (the same UID) is updated, not added twice. Needs the right to add events to the calendar and to use the file in the media library. Returns how many events were added, changed and left unchanged, and the first events that were refused.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (calendar, level) = await CalendarToolSupport.FindCalendarAsync(services, user, Read(arguments, "calendarId"), cancellationToken);

        if (calendar is null)
        {
            return CalendarToolSupport.CalendarNotFound;
        }

        if (level < CalendarAccessLevel.Write)
        {
            return "Nothing was imported: only someone who can add events to the calendar can import a file into it.";
        }

        var (path, text, error) = await CalendarMediaFiles.ReadIcsAsync(services, user, Read(arguments, "mediaPath"));

        if (error is not null)
        {
            return "Nothing was imported: " + error;
        }

        var result = await CalendarFileImport.ImportAsync(services.GetRequiredService<ICalendarImporter>(), calendar, text, CalendarUser.GetId(user));

        return CalendarToolSupport.Json(new
        {
            calendarId = calendar.ItemId,
            calendar = calendar.Name,
            file = path,
            added = result.Created,
            changed = result.Updated,
            unchanged = result.Unchanged,
            refused = result.Errors.Count,
            errors = result.Errors.Take(MaxErrors).ToList(),
            note = result.Errors.Count > MaxErrors ? $"Only the first {MaxErrors} refused events are listed." : null,
        });
    }
}

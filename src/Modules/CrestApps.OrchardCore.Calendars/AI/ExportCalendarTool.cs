using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// Gives the link that downloads a calendar as an .ics file, the calendar's Export page. The file itself is built by
/// that page when the person opens the link, with their own access to the calendar.
/// </summary>
internal sealed class ExportCalendarTool : CalendarAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "exportCalendar";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "calendarId": { "type": "string", "description": "The calendar's ID." }
      },
      "required": ["calendarId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Gives the link that downloads a calendar, with all its events, as an .ics file that Outlook, Google Calendar and phones can import. Needs the right to see the calendar.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (calendar, level) = await CalendarToolSupport.FindCalendarAsync(services, user, Read(arguments, "calendarId"), cancellationToken);

        if (calendar is null || level < CalendarAccessLevel.Read)
        {
            return CalendarToolSupport.CalendarNotFound;
        }

        var link = CalendarToolSupport.GetAdminPath(services, "CalendarFeeds", "Export", new { id = calendar.ItemId });

        return CalendarToolSupport.Json(new
        {
            calendarId = calendar.ItemId,
            calendar = calendar.Name,
            downloadLink = link,
            note = link is null
                ? "Nothing to download from here: open the calendar and choose Export to download it as an .ics file."
                : "Opening the link downloads the calendar as an .ics file.",
        });
    }
}

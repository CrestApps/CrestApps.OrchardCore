using CrestApps.OrchardCore.Calendars.Core.ICalendar;
using CrestApps.OrchardCore.Calendars.Models;

namespace CrestApps.OrchardCore.Calendars.Services;

/// <summary>
/// Imports the events of an .ics file into a calendar, as the calendar's Import page and the <c>importCalendarEvents</c>
/// AI tool do: an event imported before (by its UID) is updated instead of added again.
/// </summary>
internal static class CalendarFileImport
{
    /// <summary>
    /// The largest .ics file that can be imported, in bytes (10 MB).
    /// </summary>
    public const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Reads the events of an .ics text and imports them into a calendar.
    /// </summary>
    /// <param name="importer">The iCalendar importer.</param>
    /// <param name="calendar">The calendar the events go into.</param>
    /// <param name="text">The text of the .ics file.</param>
    /// <param name="actor">The id of the person importing the file.</param>
    /// <returns>What the import did.</returns>
    public static Task<ICalendarImportResult> ImportAsync(ICalendarImporter importer, Calendar calendar, string text, string actor)
    {
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentNullException.ThrowIfNull(calendar);

        // Times without a zone in the file are read in the calendar's own time zone.
        var events = ICalendarReader.Read(text ?? string.Empty, calendar.TimeZoneId ?? "UTC");

        return importer.ImportAsync(calendar, events, new ICalendarImportOptions { Actor = actor });
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Reads a date someone wrote in a text field, such as <c>Friday, January 15, 2027 at 6pm</c>. Only what has one meaning is
/// read: with the name of the month, or the year first. 03/04/2027 is another day in another country, so it stays a text.
/// </summary>
internal static partial class ContentCardDate
{
    private static readonly string[] _dates = ["MMMM d yyyy", "MMM d yyyy", "d MMMM yyyy", "d MMM yyyy", "yyyy-M-d"];

    private static readonly string[] _times = ["", " H:mm", " h:mm tt", " h tt"];

    private static readonly string[] _withoutTime = [.. _dates];

    private static readonly string[] _withTime = [.. _dates.SelectMany(date => _times.Skip(1).Select(time => date + time))];

    /// <summary>
    /// Reads a date.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="culture">The language of the site, tried before English.</param>
    /// <returns>The date as it is written, without a time zone, and whether it has a time, or <see langword="null"/> when the text is no date.</returns>
    public static (DateTime Date, bool HasTime)? Read(string text, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return Read(culture) ?? Read(CultureInfo.InvariantCulture);

        (DateTime Date, bool HasTime)? Read(CultureInfo culture)
        {
            // A calendar of its own counts other years than the ones people write here.
            var format = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();

            if (culture.DateTimeFormat.Calendar is GregorianCalendar)
            {
                format.MonthNames = culture.DateTimeFormat.MonthNames;
                format.MonthGenitiveNames = culture.DateTimeFormat.MonthGenitiveNames;
                format.AbbreviatedMonthNames = [.. culture.DateTimeFormat.AbbreviatedMonthNames.Select(name => name.TrimEnd('.'))];
                format.AbbreviatedMonthGenitiveNames = [.. culture.DateTimeFormat.AbbreviatedMonthGenitiveNames.Select(name => name.TrimEnd('.'))];
            }

            var written = Simplify(text, culture);

            return DateTime.TryParseExact(written, _withoutTime, format, DateTimeStyles.None, out var date)
                ? (date, false)
                : DateTime.TryParseExact(written, _withTime, format, DateTimeStyles.None, out date) ? (date, true) : null;
        }
    }

    // Takes out what doesn't change the meaning: the weekday, commas, "at", and the letters after a day.
    private static string Simplify(string text, CultureInfo culture)
    {
        text = SeparatorPattern().Replace(IsoTimePattern().Replace(text, "$1 "), " ");
        text = OrdinalPattern().Replace(text, "$1");
        text = HalfDayPattern().Replace(text, " $1M");

        var weekdays = culture.DateTimeFormat.DayNames
            .Concat(culture.DateTimeFormat.AbbreviatedDayNames)
            .Select(name => name.TrimEnd('.'))
            .ToHashSet(StringComparer.Create(culture, true));
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return string.Join(' ', words.Select(word => word.Length > 1 ? word.TrimEnd('.') : word).Skip(words.Length > 0 && weekdays.Contains(words[0].TrimEnd('.')) ? 1 : 0));
    }

    [GeneratedRegex(@"[,\s]+(?:(?:at|@|um|à|a las|alle)[,\s]+)?|\s*@\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"(?<=\d-\d\d?)(-\d\d?)T(?=\d)", RegexOptions.CultureInvariant)]
    private static partial Regex IsoTimePattern();

    [GeneratedRegex(@"\b(\d{1,2})(?:st|nd|rd|th|\.)(?=\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrdinalPattern();

    [GeneratedRegex(@"(?<=\d)\s*([ap])\.?m\b\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HalfDayPattern();
}

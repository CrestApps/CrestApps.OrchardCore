using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Packages.Core.Scorm;
using CrestApps.OrchardCore.Learning.Packages.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// Turns the values an attempt wrote down into the data of its standard. Each goes through the rules a running package
/// goes through, so nothing gets in that a package could not have written here.
/// </summary>
internal static partial class MoodlePackageValues
{
    /// <summary>
    /// Reads the data of a SCORM 1.2 attempt.
    /// </summary>
    /// <param name="attempt">The attempt.</param>
    /// <returns>The data.</returns>
    public static Scorm12Cmi ReadScorm12(MoodleRecord attempt)
    {
        // It was opened, whatever it wrote down.
        var cmi = new Scorm12Cmi { LessonStatus = "incomplete" };

        foreach (var (name, value) in Sort(attempt))
        {
            if (Scorm12DataModel.Set(cmi, name, value) == Scorm12Errors.NoError)
            {
                continue;
            }

            // A package may count to more than 100 when it says what the most is, and the total time is for Moodle to write.
            switch (name)
            {
                case "cmi.core.score.raw" when Scorm12Rules.TryParseNumber(value, out _):
                    cmi.ScoreRaw = value;
                    break;
                case "cmi.core.score.min" when Scorm12Rules.TryParseNumber(value, out _):
                    cmi.ScoreMin = value;
                    break;
                case "cmi.core.score.max" when Scorm12Rules.TryParseNumber(value, out _):
                    cmi.ScoreMax = value;
                    break;
                case "cmi.core.total_time" when Scorm12Rules.TryParseTimespan(value, out _):
                    cmi.TotalTime = value;
                    break;
            }
        }

        return cmi;
    }

    /// <summary>
    /// Reads the data of a SCORM 2004 attempt.
    /// </summary>
    /// <param name="attempt">The attempt.</param>
    /// <param name="edition">The edition of the package.</param>
    /// <returns>The data.</returns>
    public static Scorm2004Cmi ReadScorm2004(MoodleRecord attempt, int edition)
    {
        var cmi = new Scorm2004Cmi { Edition = edition, CompletionStatus = "incomplete" };

        foreach (var (name, value) in Sort(attempt))
        {
            if (Scorm2004DataModel.Set(cmi, name, value) != Scorm2004Errors.NoError &&
                name == "cmi.total_time" &&
                Scorm2004Rules.TryParseDuration(value, out _))
            {
                cmi.TotalTime = value;
            }
        }

        return cmi;
    }

    // A list grows at its end only, and its entries begin with their id and their type.
    private static IEnumerable<(string Name, string Value)> Sort(MoodleRecord attempt)
        => attempt.Values
            .Where(value => value.Key.StartsWith("cmi.", StringComparison.Ordinal) && value.Value is not null)
            .OrderBy(value => NumberPattern().Replace(value.Key, match => int.TryParse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number.ToString("D9", CultureInfo.InvariantCulture) : match.Value).Replace(".id", ".0id", StringComparison.Ordinal).Replace(".type", ".0type", StringComparison.Ordinal), StringComparer.Ordinal)
            .Select(value => (value.Key, value.Value));

    [GeneratedRegex(@"(?<=\.)\d+(?=\.|$)")]
    private static partial Regex NumberPattern();
}

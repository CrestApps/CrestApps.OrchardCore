using System.Globalization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads a Moodle assignment: its due date, its points (a scale is reported), what learners hand in (online text,
/// files, or nothing for a grade-only sign-off), the file limits, resubmission and completion on hand-in.
/// </summary>
public static class MoodleAssignments
{
    /// <summary>
    /// The most files coursework takes by default.
    /// </summary>
    public const int MaxFiles = 20;

    /// <summary>
    /// Reads an assignment.
    /// </summary>
    /// <param name="assign">The activity.</param>
    /// <returns>The settings.</returns>
    public static MoodleAssignment Read(MoodleActivity assign)
    {
        ArgumentNullException.ThrowIfNull(assign);

        var grade = Number(assign.Get("grade"));
        var assignment = new MoodleAssignment
        {
            DueUtc = Number(assign.Get("duedate")) is { } due && due > 0 ? DateTimeOffset.FromUnixTimeSeconds((long)due).UtcDateTime : null,
            MaxPoints = grade is > 0 ? grade.Value : 100,
            IsGraded = grade is not (null or 0),
            UsesScale = grade is < 0,
            AcceptsText = Config(assign, "onlinetext", "enabled") == "1",
            AcceptsFiles = Config(assign, "file", "enabled") == "1",
            AllowResubmission = assign.Get("attemptreopenmethod") is { } reopen && reopen != "none",
            CompletesOnSubmit = assign.Get("completionsubmit") == "1",
        };

        if (assignment.AcceptsFiles && Number(Config(assign, "file", "maxfilesubmissions")) is { } files && files > 0)
        {
            assignment.MaxFiles = (int)Math.Min(files, MaxFiles);
        }

        if (assignment.AcceptsFiles && Number(Config(assign, "file", "maxsubmissionsizebytes")) is { } bytes && bytes > 0)
        {
            assignment.MaxFileSizeMb = (int)Math.Max(1, Math.Ceiling(bytes / (1024m * 1024m)));
        }

        return assignment;
    }

    private static string Config(MoodleActivity assign, string plugin, string name)
        => assign.RecordsOf("plugin_config")
            .Where(config => Value(config, "subtype") == "assignsubmission" && Value(config, "plugin") == plugin && Value(config, "name") == name)
            .Select(config => Value(config, "value"))
            .FirstOrDefault();

    private static string Value(IDictionary<string, string> record, string name)
        => record.TryGetValue(name, out var value) ? value : null;

    private static decimal? Number(string value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;
}

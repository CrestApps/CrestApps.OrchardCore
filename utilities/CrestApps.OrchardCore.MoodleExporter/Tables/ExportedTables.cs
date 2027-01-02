namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <summary>
/// The tables a package has, with every column named: a column Moodle adds later is reported and not exported by accident.
/// </summary>
internal static partial class ExportedTables
{
    /// <summary>
    /// The table with the people.
    /// </summary>
    public const string Users = "user";

    /// <summary>
    /// The table with the activities of every course.
    /// </summary>
    public const string CourseModules = "course_modules";

    /// <summary>
    /// The table with the files.
    /// </summary>
    public const string Files = "files";

    /// <summary>
    /// Gets the tables, in the order they are exported.
    /// </summary>
    public static IReadOnlyList<ExportedTable> All { get; } = [.. People, .. Courses, .. Activities, .. Content, .. Competencies, .. Counted];
}

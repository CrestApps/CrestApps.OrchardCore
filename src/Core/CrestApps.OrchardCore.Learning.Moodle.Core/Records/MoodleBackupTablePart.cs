namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Where the rows of a Moodle table are in a course backup.
/// </summary>
/// <param name="Table">The table.</param>
/// <param name="File">The file, from the root of the backup, or from the folder of an activity when <paramref name="Module"/> is set.</param>
/// <param name="Path">The elements from the root of the file to the row, parted by a slash.</param>
internal sealed record MoodleBackupTablePart(string Table, string File, string Path)
{
    /// <summary>
    /// Any kind of activity.
    /// </summary>
    public const string AnyModule = "*";

    /// <summary>
    /// Gets the kind of activity whose folders have the file, <see cref="AnyModule"/> for every kind, or
    /// <see langword="null"/> when the file is not an activity's.
    /// </summary>
    public string Module { get; init; }

    /// <summary>
    /// Gets the columns the id of an element around the row, or right inside it, gives: the element, and the column.
    /// </summary>
    public IReadOnlyDictionary<string, string> Ids { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the columns the backup names in another way: the element, and the column of the table.
    /// </summary>
    public IReadOnlyDictionary<string, string> Renamed { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the columns with one value in the whole file: <c>{course}</c> is the course, <c>{module}</c> the activity.
    /// </summary>
    public IReadOnlyDictionary<string, string> Constants { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the columns that identify a row that has no id in the backup.
    /// </summary>
    public IReadOnlyList<string> Key { get; init; } = [];

    /// <summary>
    /// Gets the columns that are never read, such as a key.
    /// </summary>
    public IReadOnlySet<string> Never { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets whether the row belongs to the site and not to the course, so several backups can have it.
    /// </summary>
    public bool IsShared { get; init; }

    /// <summary>
    /// Gets whether the rows are about people, which a backup made without people doesn't have.
    /// </summary>
    public bool IsAboutPeople { get; init; }
}

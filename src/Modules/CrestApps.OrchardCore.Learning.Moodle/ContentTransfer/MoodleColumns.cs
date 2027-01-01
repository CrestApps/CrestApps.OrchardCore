namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// The columns the Moodle reader writes.
/// </summary>
public static class MoodleColumns
{
    /// <summary>
    /// Where the row's course or activity came from; the import handler finds it in the backup by it.
    /// </summary>
    public const string Source = "MoodleSource";

    /// <summary>
    /// The token of the extracted backup the row belongs to.
    /// </summary>
    public const string Workspace = "MoodleWorkspace";

    /// <summary>
    /// Why the row is not imported. The import handler fails a row that has it.
    /// </summary>
    public const string Error = "MoodleError";

    /// <summary>
    /// The kind of the reason, which the import counts the failed rows by.
    /// </summary>
    public const string ErrorCategory = "MoodleErrorCategory";
}

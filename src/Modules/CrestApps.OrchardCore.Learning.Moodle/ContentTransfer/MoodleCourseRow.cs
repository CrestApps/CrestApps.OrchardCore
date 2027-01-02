namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// A row of a Moodle backup, with what it is about.
/// </summary>
/// <param name="Cells">The cells, as the import reads them.</param>
/// <param name="ModuleId">The activity it is about, or <see langword="null"/> when it is about the course.</param>
/// <param name="Kind">What the row says.</param>
internal sealed record MoodleCourseRow(string[] Cells, string ModuleId, MoodleCourseRowKind Kind)
{
    /// <summary>
    /// Gets the message of a row that is no item.
    /// </summary>
    public string Message => Cells[5];

    /// <summary>
    /// Gets where the item of the row comes from.
    /// </summary>
    public string Source => Cells[3];

    /// <summary>
    /// Makes the row of something the import will refuse.
    /// </summary>
    /// <param name="message">Why.</param>
    /// <returns>The row.</returns>
    public MoodleCourseRow ToFailed(string message)
    {
        var cells = (string[])Cells.Clone();
        cells[5] = message;

        return new MoodleCourseRow(cells, ModuleId, MoodleCourseRowKind.NotImported);
    }
}

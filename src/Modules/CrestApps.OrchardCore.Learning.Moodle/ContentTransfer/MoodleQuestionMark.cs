namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// What an import wrote in a question of a bank, kept on the question so a later import can tell whether somebody changed
/// it since, here or in Moodle.
/// </summary>
public sealed class MoodleQuestionMark
{
    /// <summary>
    /// Gets or sets the hash of the question in Moodle.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the revision of the question as the import left it.
    /// </summary>
    public int Revision { get; set; }
}

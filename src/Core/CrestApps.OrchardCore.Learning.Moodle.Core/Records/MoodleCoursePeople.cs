namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Whether the people of a course came with it.
/// </summary>
public enum MoodleCoursePeople
{
    /// <summary>
    /// The course came with its people and their records.
    /// </summary>
    Included,

    /// <summary>
    /// The course was backed up without people: only its content can move.
    /// </summary>
    NotIncluded,

    /// <summary>
    /// Moodle replaced the names and addresses in the backup, so nobody in it can be recognized: only the content of the
    /// course can move.
    /// </summary>
    Anonymized,
}

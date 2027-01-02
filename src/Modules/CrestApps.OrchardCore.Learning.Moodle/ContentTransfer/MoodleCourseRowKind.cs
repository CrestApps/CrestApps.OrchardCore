namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// What a row of a Moodle backup says.
/// </summary>
internal enum MoodleCourseRowKind
{
    /// <summary>
    /// The course, or an activity that becomes an item.
    /// </summary>
    Item,

    /// <summary>
    /// An activity that is not imported.
    /// </summary>
    SkippedActivity,

    /// <summary>
    /// A part, such as a question or a setting, that is not imported.
    /// </summary>
    NotImported,

    /// <summary>
    /// Something a person should look at after the import.
    /// </summary>
    NeedsAttention,

    /// <summary>
    /// Something is hidden in Moodle, which a move of a whole site takes care of.
    /// </summary>
    Hidden,
}

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// What an outcome means to the owner of the site.
/// </summary>
public enum MoodleReportEffect
{
    /// <summary>
    /// The record is here.
    /// </summary>
    Carried,

    /// <summary>
    /// The record has none of its own here because another one says the same.
    /// </summary>
    Covered,

    /// <summary>
    /// The record stays in Moodle.
    /// </summary>
    LeftOut,

    /// <summary>
    /// The record here and the one in Moodle differ, and a person has to say which one is right.
    /// </summary>
    Undecided,

    /// <summary>
    /// The record could not be brought because of an error.
    /// </summary>
    Failed,
}

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// Which of the differences a list shows.
/// </summary>
public enum MoodleDifferenceState
{
    /// <summary>
    /// Those somebody has to look at.
    /// </summary>
    Open,

    /// <summary>
    /// Those somebody accepted.
    /// </summary>
    Accepted,

    /// <summary>
    /// The records that could not be compared because of an error.
    /// </summary>
    Failed,
}

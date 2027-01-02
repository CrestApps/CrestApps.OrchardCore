namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// The values of compared fields that are no text of a person. <see cref="MoodleComparisonText"/> has a word for each.
/// </summary>
public static class MoodleComparedValues
{
    /// <summary>
    /// It is so.
    /// </summary>
    public const string Yes = nameof(Yes);

    /// <summary>
    /// It is not so.
    /// </summary>
    public const string No = nameof(No);

    /// <summary>
    /// The activity is completed.
    /// </summary>
    public const string Completed = nameof(Completed);

    /// <summary>
    /// The person did the activity and failed.
    /// </summary>
    public const string Failed = nameof(Failed);

    /// <summary>
    /// The person began the activity.
    /// </summary>
    public const string InProgress = nameof(InProgress);

    /// <summary>
    /// It was begun and not finished.
    /// </summary>
    public const string NotFinished = nameof(NotFinished);
}

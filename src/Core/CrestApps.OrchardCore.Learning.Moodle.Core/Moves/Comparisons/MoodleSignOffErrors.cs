namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Why a comparison can't be signed off.
/// </summary>
public static class MoodleSignOffErrors
{
    /// <summary>
    /// The comparison has not ended, or it was canceled.
    /// </summary>
    public const string NotFinished = nameof(NotFinished);

    /// <summary>
    /// A run or a comparison came after it, so it says nothing about the site as it is now.
    /// </summary>
    public const string Outdated = nameof(Outdated);

    /// <summary>
    /// It has differences nobody accepted.
    /// </summary>
    public const string OpenDifferences = nameof(OpenDifferences);

    /// <summary>
    /// Somebody signed it before.
    /// </summary>
    public const string AlreadySigned = nameof(AlreadySigned);

    /// <summary>
    /// Somebody else changes the comparison at this moment.
    /// </summary>
    public const string Busy = nameof(Busy);
}

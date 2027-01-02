namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Why a run was not started or changed.
/// </summary>
public static class MoodleRunErrors
{
    /// <summary>
    /// Another run has not ended.
    /// </summary>
    public const string AnotherRun = nameof(AnotherRun);

    /// <summary>
    /// The source has no backups.
    /// </summary>
    public const string EmptySource = nameof(EmptySource);

    /// <summary>
    /// The source can't be read.
    /// </summary>
    public const string UnreadableSource = nameof(UnreadableSource);

    /// <summary>
    /// A question that needs an answer has none.
    /// </summary>
    public const string Unanswered = nameof(Unanswered);

    /// <summary>
    /// The run is not in a state that allows it, such as pausing a run that ended.
    /// </summary>
    public const string NotPossible = nameof(NotPossible);

    /// <summary>
    /// The run or the source does not exist.
    /// </summary>
    public const string NotFound = nameof(NotFound);

    /// <summary>
    /// There is nothing to compare, as no run brought records of the site yet.
    /// </summary>
    public const string NothingMoved = nameof(NothingMoved);

    /// <summary>
    /// The backups changed after the last run, or that run read other ones.
    /// </summary>
    public const string SourceChanged = nameof(SourceChanged);
}

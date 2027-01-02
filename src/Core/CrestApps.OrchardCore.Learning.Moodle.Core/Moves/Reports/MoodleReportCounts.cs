namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// How many records ended how.
/// </summary>
public sealed class MoodleReportCounts
{
    private readonly long[] _counts = new long[Enum.GetValues<MoodleReportEffect>().Length];

    /// <summary>
    /// Gets how many records there are.
    /// </summary>
    public long Total => _counts.Sum();

    /// <summary>
    /// Gets how many are here.
    /// </summary>
    public long Carried => this[MoodleReportEffect.Carried];

    /// <summary>
    /// Gets how many another record here stands for.
    /// </summary>
    public long Covered => this[MoodleReportEffect.Covered];

    /// <summary>
    /// Gets how many stay in Moodle.
    /// </summary>
    public long LeftOut => this[MoodleReportEffect.LeftOut];

    /// <summary>
    /// Gets how many wait for a decision.
    /// </summary>
    public long Undecided => this[MoodleReportEffect.Undecided];

    /// <summary>
    /// Gets how many could not be brought.
    /// </summary>
    public long Failed => this[MoodleReportEffect.Failed];

    /// <summary>
    /// Gets how many ended in one way.
    /// </summary>
    /// <param name="effect">The way.</param>
    /// <returns>The count.</returns>
    public long this[MoodleReportEffect effect] => _counts[(int)effect];

    /// <summary>
    /// Counts records.
    /// </summary>
    /// <param name="effect">How they ended.</param>
    /// <param name="count">How many they are.</param>
    public void Add(MoodleReportEffect effect, long count)
        => _counts[(int)effect] += count;
}

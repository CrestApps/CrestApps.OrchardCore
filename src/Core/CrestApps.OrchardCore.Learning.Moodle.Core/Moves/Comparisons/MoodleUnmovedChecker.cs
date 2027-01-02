using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Counts the records of a kind that stays in Moodle, so the comparison has a number for it too.
/// </summary>
public sealed class MoodleUnmovedChecker : IMoodleRecordChecker
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleUnmovedChecker"/> class.
    /// </summary>
    /// <param name="kind">The kind, one of <see cref="MoodleTables"/>.</param>
    /// <param name="order">Its place among the stages.</param>
    public MoodleUnmovedChecker(
        string kind,
        int order)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        Kind = kind;
        Order = order;
    }

    /// <inheritdoc/>
    public string Kind { get; }

    /// <inheritdoc/>
    public int Order { get; }

    /// <inheritdoc/>
    public Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        return Task.FromResult<IReadOnlyList<MoodleCarryPlan>>([.. records.Select(record => new MoodleCarryPlan(record) { GroupId = record.Get("courseid") }.Skip(MoodleReasons.KindNotMoved, Kind))]);
    }
}

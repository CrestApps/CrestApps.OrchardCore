namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The stages a run goes through: what carries each kind of record, or what compares it.
/// </summary>
public sealed class MoodleStages
{
    private readonly IEnumerable<IMoodleRecordCarrier> _carriers;
    private readonly IEnumerable<IMoodleRecordChecker> _checkers;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleStages"/> class.
    /// </summary>
    /// <param name="carriers">What carries each kind of record.</param>
    /// <param name="checkers">What compares each kind of record.</param>
    public MoodleStages(
        IEnumerable<IMoodleRecordCarrier> carriers,
        IEnumerable<IMoodleRecordChecker> checkers)
    {
        _carriers = carriers;
        _checkers = checkers;
    }

    /// <summary>
    /// Lists the stages, in their order.
    /// </summary>
    /// <param name="isComparison">Whether the run compares instead of carrying.</param>
    /// <returns>The stages.</returns>
    public IReadOnlyList<IMoodleRecordStage> List(bool isComparison)
        => [.. Of(isComparison).OrderBy(stage => stage.Order)];

    /// <summary>
    /// Finds the stage of a kind of record.
    /// </summary>
    /// <param name="isComparison">Whether the run compares instead of carrying.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The stage, or <see langword="null"/> when the feature that has it is off.</returns>
    public IMoodleRecordStage Find(bool isComparison, string kind)
        => Of(isComparison).FirstOrDefault(stage => string.Equals(stage.Kind, kind, StringComparison.Ordinal));

    private IEnumerable<IMoodleRecordStage> Of(bool isComparison)
        => isComparison ? _checkers : _carriers;
}

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// One choice of a compared question of a <see cref="SurveyCrossTab"/>, with how many responses of each column chose it.
/// </summary>
public sealed class SurveyCrossTabRow
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCrossTabRow"/> class.
    /// </summary>
    /// <param name="choiceId">The choice's id.</param>
    /// <param name="label">The choice's text.</param>
    /// <param name="counts">How many responses of each column chose it, in the order of the columns.</param>
    public SurveyCrossTabRow(string choiceId, string label, IReadOnlyList<long> counts)
    {
        ChoiceId = choiceId;
        Label = label;
        Counts = counts ?? [];
    }

    /// <summary>
    /// Gets the choice's id.
    /// </summary>
    public string ChoiceId { get; }

    /// <summary>
    /// Gets the choice's text.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets how many responses of each column chose it, in the order of the columns.
    /// </summary>
    public IReadOnlyList<long> Counts { get; }
}

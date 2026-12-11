namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// One column of a <see cref="SurveyCrossTab"/>: a choice of the segment question and how many completed responses
/// chose it.
/// </summary>
public sealed class SurveyCrossTabSegment
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCrossTabSegment"/> class.
    /// </summary>
    /// <param name="choiceId">The choice's id.</param>
    /// <param name="label">The choice's text.</param>
    /// <param name="responses">How many completed responses chose it.</param>
    public SurveyCrossTabSegment(string choiceId, string label, long responses)
    {
        ChoiceId = choiceId;
        Label = label;
        Responses = responses;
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
    /// Gets how many completed responses chose it.
    /// </summary>
    public long Responses { get; }
}

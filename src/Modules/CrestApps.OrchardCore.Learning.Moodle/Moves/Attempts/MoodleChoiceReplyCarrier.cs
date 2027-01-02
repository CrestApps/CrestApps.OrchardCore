using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Moves the replies to choices.
/// </summary>
internal sealed class MoodleChoiceReplyCarrier : MoodleReplyCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleChoiceReplyCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The surveys.</param>
    /// <param name="responses">The responses.</param>
    public MoodleChoiceReplyCarrier(
        MoodleLearners learners,
        MoodleSurveyItems items,
        MoodleResponses responses)
        : base(learners, items, responses)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.ChoiceAnswers;
}

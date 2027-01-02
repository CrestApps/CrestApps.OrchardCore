using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Moves the replies to feedbacks.
/// </summary>
internal sealed class MoodleFeedbackReplyCarrier : MoodleReplyCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleFeedbackReplyCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The surveys.</param>
    /// <param name="responses">The responses.</param>
    public MoodleFeedbackReplyCarrier(
        MoodleLearners learners,
        MoodleSurveyItems items,
        MoodleResponses responses)
        : base(learners, items, responses)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.FeedbackCompletions;
}

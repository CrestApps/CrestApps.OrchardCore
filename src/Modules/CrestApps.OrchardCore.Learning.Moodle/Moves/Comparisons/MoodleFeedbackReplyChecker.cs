using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the replies to feedbacks.
/// </summary>
internal sealed class MoodleFeedbackReplyChecker : MoodleReplyChecker
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleFeedbackReplyChecker"/> class.
    /// </summary>
    /// <param name="responses">The responses.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleFeedbackReplyChecker(
        MoodleResponses responses,
        IClock clock,
        ILocalClock localClock)
        : base(responses, clock, localClock)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.FeedbackCompletions;
}

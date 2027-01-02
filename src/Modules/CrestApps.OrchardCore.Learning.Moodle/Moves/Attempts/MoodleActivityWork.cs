using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// What a learner did in an activity, while it is moved.
/// </summary>
/// <param name="ItemId">The course item the activity became, or <see langword="null"/> in a dry run before it exists.</param>
/// <param name="Learner">The learner, or <see langword="null"/> in a dry run before they exist.</param>
internal sealed record MoodleActivityWork(string ItemId, MoodleLearner Learner)
{
    /// <summary>
    /// Gets or sets what the stage worked out for the record.
    /// </summary>
    public object Content { get; set; }
}

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// When a choice shows its totals to learners.
/// </summary>
public enum MoodleSurveyResults
{
    /// <summary>Never.</summary>
    Never,

    /// <summary>After the learner answered.</summary>
    AfterAnswer,

    /// <summary>After the choice closed.</summary>
    AfterClose,

    /// <summary>Always.</summary>
    Always,
}

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The kinds of question a survey of the site has.
/// </summary>
public enum MoodleSurveyQuestionKind
{
    /// <summary>One option.</summary>
    SingleChoice,

    /// <summary>Several options.</summary>
    MultipleChoice,

    /// <summary>A written answer.</summary>
    Text,

    /// <summary>A number.</summary>
    Number,
}

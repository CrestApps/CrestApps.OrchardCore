namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A Moodle feedback or choice, as a survey of the site.
/// </summary>
public sealed class MoodleSurvey
{
    /// <summary>Gets the questions.</summary>
    public IList<MoodleSurveyQuestion> Questions { get; } = [];

    /// <summary>Gets the kinds of item that were left out, such as <c>captcha</c>.</summary>
    public IList<string> Skipped { get; } = [];

    /// <summary>Gets or sets whether answers are anonymous.</summary>
    public bool Anonymous { get; set; }

    /// <summary>Gets or sets whether a learner may change their answer.</summary>
    public bool AllowChangeAnswer { get; set; }

    /// <summary>Gets or sets when it closes, in UTC.</summary>
    public DateTime? CloseUtc { get; set; }

    /// <summary>Gets or sets when learners see the totals.</summary>
    public MoodleSurveyResults Results { get; set; }
}

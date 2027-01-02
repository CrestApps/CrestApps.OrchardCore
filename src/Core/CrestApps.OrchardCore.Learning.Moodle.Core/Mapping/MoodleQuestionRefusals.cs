namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Why a Moodle question was not imported.
/// </summary>
public static class MoodleQuestionRefusals
{
    /// <summary>The question type has no question type on the site; the detail names it.</summary>
    public const string UnsupportedType = "UnsupportedType";

    /// <summary>The question text shows a picture or media, which the import does not bring yet.</summary>
    public const string Picture = "Picture";

    /// <summary>An answer holds a picture or media where the question type keeps plain text.</summary>
    public const string MarkupInAnswer = "MarkupInAnswer";

    /// <summary>The question has no answer worth the full mark.</summary>
    public const string NoRightAnswer = "NoRightAnswer";

    /// <summary>An answer cannot be kept; the detail is the answer.</summary>
    public const string UnsupportedAnswer = "UnsupportedAnswer";
}

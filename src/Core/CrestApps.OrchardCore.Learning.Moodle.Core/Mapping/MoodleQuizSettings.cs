using System.Globalization;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Maps the settings of a Moodle quiz the site keeps: questions per page, the question behaviour and the review options
/// per moment.
/// </summary>
public static class MoodleQuizSettings
{
    // The moments of Moodle's review options, as bits of each review field (mod_quiz display_options).
    private const int During = 0x10000;
    private const int ImmediatelyAfter = 0x01000;
    private const int LaterWhileOpen = 0x00100;
    private const int AfterClose = 0x00010;

    /// <summary>
    /// Gets the questions per page, 0 for every question on one page.
    /// </summary>
    /// <param name="quiz">The quiz.</param>
    /// <returns>The number.</returns>
    public static int QuestionsPerPage(MoodleActivity quiz)
    {
        ArgumentNullException.ThrowIfNull(quiz);

        return int.TryParse(quiz.Get("questionsperpage"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var perPage) && perPage > 0 ? perPage : 0;
    }

    /// <summary>
    /// Gets when the learner gets feedback on an answer: immediately for Moodle's immediate feedback and interactive
    /// behaviours (with or without certainty-based marking), after the attempt otherwise.
    /// </summary>
    /// <param name="quiz">The quiz.</param>
    /// <returns>The feedback mode.</returns>
    public static global::CrestApps.OrchardCore.Surveys.Models.FeedbackMode FeedbackMode(MoodleActivity quiz)
    {
        ArgumentNullException.ThrowIfNull(quiz);

        return quiz.Get("preferredbehaviour") is "immediatefeedback" or "immediatecbm" or "interactive" or "interactivecountback"
            ? global::CrestApps.OrchardCore.Surveys.Models.FeedbackMode.Immediate
            : global::CrestApps.OrchardCore.Surveys.Models.FeedbackMode.Deferred;
    }

    /// <summary>
    /// Gets what the learner sees of an attempt at each moment of the review: the marks, the right answers, the feedback
    /// on each answer and the general feedback, at a moment the attempt itself may be reviewed.
    /// </summary>
    /// <param name="quiz">The quiz.</param>
    /// <returns>The review options.</returns>
    public static SurveyReviewSettings ReviewOptions(MoodleActivity quiz)
    {
        ArgumentNullException.ThrowIfNull(quiz);

        return new SurveyReviewSettings
        {
            During = Shows(quiz, During),
            ImmediatelyAfter = Shows(quiz, ImmediatelyAfter),
            LaterWhileOpen = Shows(quiz, LaterWhileOpen),
            AfterClose = Shows(quiz, AfterClose),
        };
    }

    /// <summary>
    /// Tells whether a quiz has review options at all; an older backup without them keeps the site's review policy.
    /// </summary>
    /// <param name="quiz">The quiz.</param>
    /// <returns><see langword="true"/> when the quiz names its review options.</returns>
    public static bool HasReviewOptions(MoodleActivity quiz)
        => quiz?.Get("reviewattempt") is not null;

    private static ReviewShows Shows(MoodleActivity quiz, int moment)
    {
        if ((Bits(quiz, "reviewattempt") & moment) == 0)
        {
            return ReviewShows.None;
        }

        // Moodle shows the learner's own answers whenever it lets them review the attempt.
        var shows = ReviewShows.Responses;

        if ((Bits(quiz, "reviewmarks") & moment) != 0)
        {
            shows |= ReviewShows.Score;
        }

        if ((Bits(quiz, "reviewrightanswer") & moment) != 0)
        {
            shows |= ReviewShows.RightAnswers;
        }

        if ((Bits(quiz, "reviewspecificfeedback") & moment) != 0)
        {
            shows |= ReviewShows.Feedback;
        }

        if ((Bits(quiz, "reviewgeneralfeedback") & moment) != 0)
        {
            shows |= ReviewShows.GeneralFeedback;
        }

        return shows;
    }

    private static int Bits(MoodleActivity quiz, string name)
        => int.TryParse(quiz.Get(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bits) ? bits : 0;
}

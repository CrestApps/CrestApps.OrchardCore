using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Scoring;

/// <summary>
/// Keeps of an answer's feedback only what the review policy allows a respondent to see of an answer checked with
/// immediate feedback. The check itself and the form that shows a checked answer again use it, so both show the same.
/// </summary>
public static class SurveyFeedbackFilter
{
    /// <summary>
    /// Filters the feedback of an answer checked during a response.
    /// </summary>
    /// <param name="feedback">The scorer's feedback, or <see langword="null"/>.</param>
    /// <param name="shows">What the review policy allows for that answer now.</param>
    /// <param name="marked">Whether the answer can be right or wrong (<see cref="SurveyScoringKeys.MarksAnswers"/>). A
    /// scorer finds an answer wrong when nothing says what is right, so any other answer is not said to be either.</param>
    /// <returns>The feedback to show, or <see langword="null"/> when nothing shows.</returns>
    public static SurveyAnswerFeedback ForCheckedAnswer(SurveyAnswerFeedback feedback, ReviewShows shows, bool marked)
    {
        if (feedback is null || shows == ReviewShows.None)
        {
            return null;
        }

        return new SurveyAnswerFeedback
        {
            Correct = marked && (shows & (ReviewShows.Feedback | ReviewShows.RightAnswers | ReviewShows.Score)) != 0 ? feedback.Correct : null,
            RightAnswer = (shows & ReviewShows.RightAnswers) != 0 ? feedback.RightAnswer : null,
            CorrectChoiceIds = (shows & ReviewShows.RightAnswers) != 0 ? feedback.CorrectChoiceIds : [],
            Feedback = marked && (shows & ReviewShows.Feedback) != 0 ? feedback.Feedback : null,
            ChoiceFeedback = (shows & ReviewShows.Feedback) != 0 ? feedback.ChoiceFeedback : [],
            GeneralFeedback = (shows & ReviewShows.GeneralFeedback) != 0 ? feedback.GeneralFeedback : null,
        };
    }
}

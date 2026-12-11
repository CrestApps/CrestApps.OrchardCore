using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// Turns the error codes of <see cref="ISubmissionService"/> into text for people: the learner's words for handing in
/// work, and the grader's for grading, returning and signing off. The coursework pages and the coursework AI tools both
/// show these texts.
/// </summary>
public sealed class CourseworkErrorText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkErrorText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CourseworkErrorText(IStringLocalizer<CourseworkErrorText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the text of an error of handing in work, for the learner.
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString ForLearner(string error)
        => error switch
        {
            SubmissionErrors.NotEnrolled => S["You need an active enrollment in the course to hand in work."],
            SubmissionErrors.NotCoursework => S["This is not coursework of your course."],
            SubmissionErrors.AccessEnded => S["Your access to this course has ended, so work can no longer be handed in."],
            SubmissionErrors.NotAvailableYet => S["This coursework is not open to you yet."],
            SubmissionErrors.Empty => S["Type your answer or choose a file to hand in."],
            SubmissionErrors.TextRequired => S["Type your answer to hand in."],
            SubmissionErrors.FilesRequired => S["Choose a file to hand in."],
            SubmissionErrors.FilesNotAllowed => S["This coursework takes typed answers only, not files."],
            SubmissionErrors.ExtensionNotAllowed => S["A file is of a type this coursework does not take."],
            SubmissionErrors.FileTooLarge => S["A file is larger than this coursework allows."],
            SubmissionErrors.TooManyFiles => S["You chose more files than this coursework allows."],
            SubmissionErrors.TextTooLong => S["Your answer is too long."],
            SubmissionErrors.FileRefused => S["A file was refused, for instance by the virus scanner. Nothing was handed in."],
            SubmissionErrors.AlreadySubmitted => S["You already handed this work in. You can hand it in again only if a grader returns it."],
            SubmissionErrors.AlreadyGraded => S["Your work is graded, so it cannot be handed in again."],
            SubmissionErrors.Busy => S["Your work is being saved. Try again in a moment."],
            SubmissionErrors.Closed => S["This coursework no longer takes work: it closed some days after the due date."],
            SubmissionErrors.SignOffOnly => S["Nothing is handed in for this coursework: a grader signs it off."],
            _ => S["Your work could not be handed in."],
        };

    /// <summary>
    /// Gets the text of an error of grading, returning or signing off work, for the grader.
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString ForGrader(string error)
        => error switch
        {
            SubmissionErrors.ReasonRequired => S["Say why the work is graded again. The earlier grade is kept."],
            SubmissionErrors.InvalidScore => S["Choose a level for every criterion, or give points between zero and the most the work is out of."],
            SubmissionErrors.NotGradable => S["This submission cannot be graded: the learner handed in a newer one, or it is with the learner to hand in again."],
            SubmissionErrors.OwnSubmission => S["Nobody grades their own work."],
            SubmissionErrors.Busy => S["The submission or the learner's enrollment is being changed. Try again in a moment."],
            SubmissionErrors.FeedbackTooLong => S["The feedback is too long: it can be up to {0} characters.", CourseworkConstants.MaxFeedbackLength],
            SubmissionErrors.ReasonTooLong => S["The reason is too long: it can be up to {0} characters.", CourseworkConstants.MaxReasonLength],
            SubmissionErrors.EnrollmentNotActive => S["The learner's enrollment is not active (suspended, ended or withdrawn), so the grade cannot count in the course grade. Nothing was changed. Make the enrollment active, then grade again."],
            SubmissionErrors.NotRecorded => S["The grade could not be recorded in the learner's progress, for instance because the item is no longer in the course. Nothing was changed."],
            SubmissionErrors.OverrideRequired => S["The work is already graded: changing its grade needs Override grades."],
            _ => S["The submission could not be changed."],
        };

    /// <summary>
    /// Gets the text of an error of opening a sign-off, for the grader.
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString ForSignOff(string error)
        => error switch
        {
            SubmissionErrors.NotSignOff => S["This coursework takes work from learners; grade what they hand in instead."],
            SubmissionErrors.OwnSubmission => S["Nobody signs off their own work."],
            SubmissionErrors.NotEnrolled => S["The learner has no active enrollment in the course of this coursework."],
            _ => ForGrader(error),
        };
}

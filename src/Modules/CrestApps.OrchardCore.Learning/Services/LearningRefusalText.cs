using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Turns the refusal codes of the Learning services into localized text for people.
/// </summary>
public sealed class LearningRefusalText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningRefusalText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LearningRefusalText(IStringLocalizer<LearningRefusalText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the text of a refusal code. An unknown code, such as one of a custom release rule, is returned as is.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The text, or <see langword="null"/> without a code.</returns>
    public LocalizedString Get(string code)
        => code switch
        {
            null or "" => null,
            LearningRefusals.ReasonRequired => S["A reason is required."],
            LearningRefusals.NotActive => S["Only an active enrollment can be approved."],
            LearningRefusals.CourseUnavailable => S["The course is not available."],
            LearningRefusals.ItemNotFound => S["The course item was not found."],
            LearningRefusals.NoAccess => S["You do not have access to this course."],
            LearningRefusals.Busy => S["Someone else is changing this enrollment. Try again."],
            LearningRefusals.NotAvailableYet => S["This item is not available yet."],
            LearningRefusals.NotAvailable => S["This item is not available."],
            LearningRefusals.OpensLater => S["This item opens later."],
            LearningRefusals.CourseNotStarted => S["The course has not started yet."],
            LearningRefusals.NotInOutline => S["This item is not part of the course outline."],
            LearningRefusals.NotTracked => S["This text is shown in place and takes no progress."],
            LearningRefusals.NotApprover => S["Only course staff in the role the course names may approve its completion."],
            LearningRefusals.Restricted => S["This item is open only to some learners."],
            LearningRefusals.CompleteEarlierItem => S["Complete the earlier item first."],
            LearningRefusals.ReachEarlierScore => S["Reach the required score on the earlier item first."],
            LearningRefusals.NotMarkedDone => S["This item is not completed by marking it done."],
            LearningRefusals.NoStatement => S["This item has no statement to confirm."],
            LearningRefusals.ConfirmStatement => S["Tick the statement to confirm it."],
            _ => new LocalizedString(code, code, resourceNotFound: true),
        };

    /// <summary>
    /// Gets the text of an enrollment error code (<see cref="EnrollmentErrors"/>), as the Enrollments pages and the
    /// enrollment AI tools show it.
    /// </summary>
    /// <param name="errorCode">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString GetEnrollmentError(string errorCode)
        => errorCode switch
        {
            EnrollmentErrors.CourseNotFound => S["The course does not exist or is not published."],
            EnrollmentErrors.PrerequisitesNotMet => S["The learner does not meet the course's prerequisites (courses, certifications or skills). Tick \"Skip prerequisites\" to enroll anyway."],
            EnrollmentErrors.InvalidTransition => S["The enrollment cannot make this change in its current state."],
            EnrollmentErrors.ReasonRequired => S["Give a reason for this change."],
            EnrollmentErrors.Busy => S["Someone else is changing this enrollment. Try again."],
            EnrollmentErrors.NotFound => S["The enrollment was not found."],
            _ => S["The enrollment could not be changed."],
        };

    /// <summary>
    /// Gets the text of an error of self-enrollment, as the course page and the learner's AI tools show it.
    /// </summary>
    /// <param name="errorCode">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString GetSelfEnrollmentError(string errorCode)
        => errorCode switch
        {
            EnrollmentErrors.InvalidKey => S["The enrollment key is not right."],
            EnrollmentErrors.TooManyAttempts => S["Too many wrong keys. Try again in 15 minutes."],
            EnrollmentErrors.Busy => S["Your enrollment is being processed. Try again in a moment."],
            EnrollmentErrors.Closed => S["This course does not take enrollments on its page."],
            EnrollmentErrors.PrerequisitesNotMet => S["Meet the course's prerequisites first: the courses, certifications or skills it requires."],
            EnrollmentErrors.CourseNotFound => S["The course is not available."],
            _ => S["You could not be enrolled. Try again."],
        };
}

using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Core.Surveys;

/// <summary>
/// How Learning ties surveys and their responses to its records: course items own surveys, and responses belong to an
/// enrollment (or, for anonymous course surveys, only to the course).
/// </summary>
public static class LearningSurveyContexts
{
    /// <summary>
    /// The context kind of a response given by a learner through an enrollment.
    /// </summary>
    public const string EnrollmentKind = "LearningEnrollment";

    /// <summary>
    /// The context kind of an anonymous response to a course survey: it names the course and nobody in it.
    /// </summary>
    public const string CourseKind = "LearningCourse";

    /// <summary>
    /// The context kind of a response about a completed course, given later by the learner or the learner's manager.
    /// </summary>
    public const string EvaluationKind = "LearningEvaluation";

    /// <summary>
    /// The response property that holds the id of the course.
    /// </summary>
    public const string CourseIdProperty = "CourseId";

    /// <summary>
    /// The response property that holds the id of the enrollment (identified responses only).
    /// </summary>
    public const string EnrollmentIdProperty = "EnrollmentId";

    /// <summary>
    /// The response property that holds the id of the course item.
    /// </summary>
    public const string CourseItemIdProperty = "CourseItemId";

    /// <summary>
    /// Gets the owner of the survey of a course item.
    /// </summary>
    /// <param name="contentItemId">The id of the course item.</param>
    /// <returns>The owner.</returns>
    public static RecordRef Owner(string contentItemId)
        => new(RecordKinds.ContentItem, contentItemId);

    /// <summary>
    /// Gets the context of a response given through an enrollment.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <returns>The context.</returns>
    public static RecordRef Enrollment(string enrollmentId)
        => new(EnrollmentKind, enrollmentId);

    /// <summary>
    /// Gets the context of an anonymous response to a course survey.
    /// </summary>
    /// <param name="courseId">The course.</param>
    /// <returns>The context.</returns>
    public static RecordRef Course(string courseId)
        => new(CourseKind, courseId);

    /// <summary>
    /// Gets the context of a response about a completed enrollment, given later by the learner or the learner's manager.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <returns>The context.</returns>
    public static RecordRef Evaluation(string enrollmentId)
        => new(EvaluationKind, enrollmentId);

    /// <summary>
    /// Gets whether a survey owner is a content item, so it may be a course item.
    /// </summary>
    /// <param name="owner">The owner, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is a content item.</returns>
    public static bool IsContentOwner(RecordRef? owner)
        => owner is { } value && !value.IsEmpty && string.Equals(value.Kind, RecordKinds.ContentItem, StringComparison.Ordinal);

    /// <summary>
    /// Gets the enrollment a response was given through.
    /// </summary>
    /// <param name="response">The response, or <see langword="null"/>.</param>
    /// <returns>The id of the enrollment, or <see langword="null"/> when the response does not belong to one.</returns>
    public static string EnrollmentIdOf(SurveyResponse response)
        => response?.Context is { } context && string.Equals(context.Kind, EnrollmentKind, StringComparison.Ordinal) ? context.Id : null;

    /// <summary>
    /// Gets the completed enrollment a response evaluates.
    /// </summary>
    /// <param name="response">The response, or <see langword="null"/>.</param>
    /// <returns>The id of the enrollment, or <see langword="null"/> when the response evaluates none.</returns>
    public static string EvaluatedEnrollmentIdOf(SurveyResponse response)
        => response?.Context is { } context && string.Equals(context.Kind, EvaluationKind, StringComparison.Ordinal) ? context.Id : null;
}

namespace CrestApps.OrchardCore.Learning.Surveys;

/// <summary>
/// The constants of Learning Surveys: the course survey and choice course items, whose questions live in a survey of
/// the Surveys module that each item owns.
/// </summary>
public static class LearningSurveysConstants
{
    /// <summary>
    /// The feature id.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.Learning.Surveys";

    /// <summary>
    /// The feature that asks learners and their managers how a completed course worked out.
    /// </summary>
    public const string EvaluationsFeature = "CrestApps.OrchardCore.Learning.Surveys.Evaluations";

    /// <summary>
    /// The kind of the follow-up that asks after a course is completed.
    /// </summary>
    public const string EvaluationFollowUpKind = "LearningEvaluation";

    /// <summary>
    /// The name of the recipe and deployment step of the evaluation rules.
    /// </summary>
    public const string EvaluationRulesStep = "LearningEvaluationRules";

    /// <summary>
    /// The course item kind of course surveys and choices.
    /// </summary>
    public const string SurveyKind = "Survey";

    /// <summary>
    /// The name of the survey template feedback survey items start from, which this feature seeds.
    /// </summary>
    public const string CourseFeedbackTemplate = "course-feedback";

    /// <summary>
    /// The name of the survey template of a training needs assessment.
    /// </summary>
    public const string NeedsAssessmentTemplate = "training-needs-assessment";

    /// <summary>
    /// The name of the survey template a learner answers some time after a course.
    /// </summary>
    public const string LearnerFollowUpTemplate = "training-follow-up-learner";

    /// <summary>
    /// The name of the survey template a learner's manager answers some time after a course.
    /// </summary>
    public const string ManagerFollowUpTemplate = "training-follow-up-manager";

    /// <summary>
    /// The hidden survey variable that holds the title of the course an evaluation is about.
    /// </summary>
    public const string CourseVariable = "course";

    /// <summary>
    /// The hidden survey variable that holds the name of the learner an evaluation is about. An anonymous survey does not
    /// get it.
    /// </summary>
    public const string LearnerVariable = "learner";

    /// <summary>
    /// The hidden survey variable that tells a manager who can read their answers, as a sentence.
    /// </summary>
    public const string ReadersVariable = "readers";

    /// <summary>
    /// The content types.
    /// </summary>
    public static class ContentTypes
    {
        /// <summary>
        /// A survey of several questions about the course.
        /// </summary>
        public const string FeedbackSurvey = "FeedbackSurvey";

        /// <summary>
        /// One question learners answer by picking a choice, as a poll.
        /// </summary>
        public const string Choice = "Choice";
    }
}

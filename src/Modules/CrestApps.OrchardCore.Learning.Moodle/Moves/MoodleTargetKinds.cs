namespace CrestApps.OrchardCore.Learning.Moodle.Moves;

/// <summary>
/// The kinds of records a move makes here, as the ledger names them.
/// </summary>
internal static class MoodleTargetKinds
{
    /// <summary>
    /// A user.
    /// </summary>
    public const string User = "User";

    /// <summary>
    /// A cohort.
    /// </summary>
    public const string Cohort = "Cohort";

    /// <summary>
    /// A member of a cohort.
    /// </summary>
    public const string CohortMember = "CohortMember";

    /// <summary>
    /// A category of courses.
    /// </summary>
    public const string CourseCategory = "CourseCategory";

    /// <summary>
    /// A person on the staff of a course, by the id of the user.
    /// </summary>
    public const string CourseStaff = "CourseStaff";

    /// <summary>
    /// An enrollment.
    /// </summary>
    public const string Enrollment = "Enrollment";

    /// <summary>
    /// A grade scale.
    /// </summary>
    public const string GradeScale = "GradeScale";

    /// <summary>
    /// The response to a quiz or a survey.
    /// </summary>
    public const string SurveyResponse = "SurveyResponse";

    /// <summary>
    /// A survey, for answers of which nobody may know which response they became.
    /// </summary>
    public const string Survey = "Survey";

    /// <summary>
    /// What a learner did in a course package.
    /// </summary>
    public const string PackageState = "LearningPackageState";

    /// <summary>
    /// Work a learner handed in.
    /// </summary>
    public const string Submission = "LearningSubmission";

    /// <summary>
    /// A skill.
    /// </summary>
    public const string Skill = "Skill";

    /// <summary>
    /// A skill a person holds.
    /// </summary>
    public const string SkillAssignment = "SkillAssignment";

    /// <summary>
    /// How far a person is on a learning path.
    /// </summary>
    public const string PathProgress = "LearningPathProgress";

    /// <summary>
    /// An item of the archive.
    /// </summary>
    public const string ArchiveItem = "MoodleArchiveItem";
}

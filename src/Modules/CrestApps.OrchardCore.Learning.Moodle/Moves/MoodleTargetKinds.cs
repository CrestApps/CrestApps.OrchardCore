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
}

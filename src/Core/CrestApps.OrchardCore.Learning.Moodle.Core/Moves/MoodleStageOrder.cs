namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The order of the stages of a run: what a record needs comes before it.
/// </summary>
public static class MoodleStageOrder
{
    /// <summary>
    /// The people.
    /// </summary>
    public const int People = 100;

    /// <summary>
    /// The roles in the whole site.
    /// </summary>
    public const int SiteRoles = 200;

    /// <summary>
    /// The course categories.
    /// </summary>
    public const int Categories = 300;

    /// <summary>
    /// The cohorts.
    /// </summary>
    public const int Cohorts = 400;

    /// <summary>
    /// The people of the cohorts.
    /// </summary>
    public const int CohortMembers = 410;

    /// <summary>
    /// The courses.
    /// </summary>
    public const int Courses = 500;

    /// <summary>
    /// What is graded in the courses.
    /// </summary>
    public const int GradeItems = 520;

    /// <summary>
    /// How the courses are graded.
    /// </summary>
    public const int Gradebooks = 530;

    /// <summary>
    /// The letters courses give for grades.
    /// </summary>
    public const int GradeScales = 540;

    /// <summary>
    /// The course staff.
    /// </summary>
    public const int CourseStaff = 600;

    /// <summary>
    /// The enrolments.
    /// </summary>
    public const int Enrolments = 700;

    /// <summary>
    /// The completed activities.
    /// </summary>
    public const int ActivityCompletion = 800;

    /// <summary>
    /// The attempts, submissions and package tracks.
    /// </summary>
    public const int Attempts = 900;

    /// <summary>
    /// The score of a quiz from all its attempts, after the attempts.
    /// </summary>
    public const int QuizGrades = 950;

    /// <summary>
    /// The grades.
    /// </summary>
    public const int Grades = 1000;

    /// <summary>
    /// The completed courses.
    /// </summary>
    public const int CourseCompletion = 1100;

    /// <summary>
    /// The certificates and badges.
    /// </summary>
    public const int Certificates = 1200;

    /// <summary>
    /// The competencies, and who is proficient in them.
    /// </summary>
    public const int Competencies = 1300;

    /// <summary>
    /// Courses are published once everything about them is there.
    /// </summary>
    public const int PublishedCourses = 1350;

    /// <summary>
    /// The learning plans, whose paths can be published only when their courses are.
    /// </summary>
    public const int LearningPlans = 1360;

    /// <summary>
    /// What is kept as a read-only archive.
    /// </summary>
    public const int Archive = 1400;

    /// <summary>
    /// What is in Moodle no more, which is known once everything else was looked at.
    /// </summary>
    public const int DeletedRecords = 1500;
}

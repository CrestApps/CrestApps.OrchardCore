namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The kinds in the ledger that are no table of Moodle.
/// </summary>
public static class MoodleLedgerKinds
{
    /// <summary>
    /// What the course importer says about parts and settings of a course.
    /// </summary>
    public const string CourseNotes = "course_notes";

    /// <summary>
    /// Whether a course was published.
    /// </summary>
    public const string PublishedCourses = "course_published";

    /// <summary>
    /// The staff of a course that had their role on a category above it in Moodle.
    /// </summary>
    public const string CategoryStaff = "category_staff";

    /// <summary>
    /// The site roles of people who teach, which their place on the staff of a course needs.
    /// </summary>
    public const string StaffSiteRoles = "staff_site_roles";

    /// <summary>
    /// How a course is graded.
    /// </summary>
    public const string Gradebooks = "course_gradebook";

    /// <summary>
    /// What makes the grades of a course differ here.
    /// </summary>
    public const string GradingNotes = "course_grading_notes";

    /// <summary>
    /// The attempts of a person on a package, which Moodle keeps as a row for each value.
    /// </summary>
    public const string PackageHistory = "scorm_history";

    /// <summary>
    /// The work of a team, once for each member. Moodle has it once for the team.
    /// </summary>
    public const string TeamWork = "assign_team_work";

    /// <summary>
    /// The longer time a teacher gave a person who has not handed in yet.
    /// </summary>
    public const string ExtensionNotes = "assign_extension_notes";

    /// <summary>
    /// The drafts of digital credentials made of badges, by the id of the badge.
    /// </summary>
    public const string BadgeCredentials = "badge_credentials";

    /// <summary>
    /// What is written in an activity that is not imported, by the id of the activity.
    /// </summary>
    public const string ArchivedActivities = "archive_activities";

    /// <summary>
    /// What an earlier run brought and a newer package of the site does not have any more.
    /// </summary>
    public const string DeletedRecords = "deleted_records";

    /// <summary>
    /// Gets a value indicating whether a kind is no table of Moodle, but work a run does here with what it brought.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when Moodle has no such rows.</returns>
    public static bool IsOurs(string kind)
        => IsNote(kind) || kind is PublishedCourses or CategoryStaff or StaffSiteRoles or Gradebooks or TeamWork or BadgeCredentials or ArchivedActivities;

    /// <summary>
    /// Gets a value indicating whether a kind is a list of things a person should know, and no record at all.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for notes.</returns>
    public static bool IsNote(string kind)
        => kind is CourseNotes or GradingNotes or ExtensionNotes or DeletedRecords;
}

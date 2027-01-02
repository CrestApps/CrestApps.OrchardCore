namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A course completion criterion of a Moodle course.
/// </summary>
public sealed class MoodleCompletionCriterion
{
    /// <summary>The criterion type of self completion.</summary>
    public const int Self = 1;

    /// <summary>The criterion type of a date.</summary>
    public const int Date = 2;

    /// <summary>The criterion type of unenrolment.</summary>
    public const int Unenrol = 3;

    /// <summary>The criterion type of an activity.</summary>
    public const int Activity = 4;

    /// <summary>The criterion type of an enrolment duration.</summary>
    public const int Duration = 5;

    /// <summary>The criterion type of a course grade.</summary>
    public const int Grade = 6;

    /// <summary>The criterion type of a role's manual completion.</summary>
    public const int Role = 7;

    /// <summary>The criterion type of another course's completion.</summary>
    public const int Course = 8;

    /// <summary>Gets or sets the criterion type.</summary>
    public int Type { get; set; }

    /// <summary>Gets or sets the course module id of an activity criterion.</summary>
    public string ModuleId { get; set; }

    /// <summary>Gets or sets the grade to pass of a grade criterion, in course grade points.</summary>
    public decimal? GradePass { get; set; }

    /// <summary>Gets or sets the short name of the role of a role criterion, such as <c>editingteacher</c>.</summary>
    public string RoleShortName { get; set; }
}

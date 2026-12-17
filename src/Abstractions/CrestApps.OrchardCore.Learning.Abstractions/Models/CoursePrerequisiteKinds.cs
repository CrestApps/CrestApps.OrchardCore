namespace CrestApps.OrchardCore.Learning.Models;

/// <summary>
/// The kinds of <see cref="CoursePrerequisite"/> that Learning answers. The kind is an open string: another module can
/// answer its own kind with an <c>ICoursePrerequisiteEvaluator</c>.
/// </summary>
public static class CoursePrerequisiteKinds
{
    /// <summary>
    /// Another course, completed at least once. The id is the course's content item id.
    /// </summary>
    public const string Course = "Course";

    /// <summary>
    /// A Skills certification the learner holds a valid certificate of today. The id is the certification's id. It is
    /// answered while the Skills feature is on.
    /// </summary>
    public const string Certification = "Certification";

    /// <summary>
    /// A Skills skill the learner holds today, at any level. The id is the skill's id. It is answered while the Skills
    /// feature is on.
    /// </summary>
    public const string Skill = "Skill";
}

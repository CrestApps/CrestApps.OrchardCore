namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A question bank category of a Moodle course.
/// </summary>
public sealed class MoodleQuestionCategory
{
    /// <summary>Gets or sets the category id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the id of the category above it, or 0.</summary>
    public string ParentId { get; set; }

    /// <summary>Gets or sets the latest version of each of its questions.</summary>
    public IList<MoodleQuestion> Questions { get; set; } = [];
}

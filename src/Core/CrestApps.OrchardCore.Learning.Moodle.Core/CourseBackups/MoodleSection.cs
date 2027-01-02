namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A section of a Moodle course.
/// </summary>
public sealed class MoodleSection
{
    /// <summary>Gets or sets the section id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the section number, 0 for the general section.</summary>
    public int Number { get; set; }

    /// <summary>Gets or sets the name, or <see langword="null"/> when Moodle names it by its number.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the summary, in HTML.</summary>
    public string Summary { get; set; }

    /// <summary>Gets or sets whether students see it.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>
    /// Gets or sets the instance id of the subsection activity this section belongs to, or <see langword="null"/> for a
    /// section of the course itself.
    /// </summary>
    public string SubsectionId { get; set; }

    /// <summary>Gets or sets the course module ids of its activities, in order.</summary>
    public IList<string> Sequence { get; set; } = [];
}

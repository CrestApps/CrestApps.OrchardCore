using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One uploaded course backup of a <see cref="MoodleSource"/>.
/// </summary>
public sealed class MoodleSourceFile
{
    /// <summary>
    /// Gets or sets the id of the file in its source.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name it was uploaded under.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the path it is stored under.
    /// </summary>
    public string StoredPath { get; set; }

    /// <summary>
    /// Gets or sets its size in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of its content.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the course in it.
    /// </summary>
    public MoodleSourceCourse Course { get; set; }
}

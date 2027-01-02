namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One of the files a package of a Moodle site is made of.
/// </summary>
public sealed class MoodleSourceVolume
{
    /// <summary>
    /// Gets or sets its name, as the manifest of the package gives it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets its size in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets its SHA-256 hash, which says that it arrived whole.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the key it is stored under, or <see langword="null"/> while it isn't here.
    /// </summary>
    public string StorageKey { get; set; }
}

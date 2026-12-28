namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A stylesheet or script tag of a template.
/// </summary>
/// <param name="Name">The resource's name.</param>
/// <param name="IsScript">Whether it is a script tag.</param>
/// <param name="Source">The file the tag names, or <see langword="null"/> when it asks for the resource by name only.</param>
/// <param name="Version">The version the tag asks for.</param>
public sealed record ThemeResourceTag(string Name, bool IsScript, string Source, string Version)
{
    /// <summary>
    /// Gets whether the tag names a file that a Liquid template can name too, rather than one worked out in code.
    /// </summary>
    public bool HasStaticSource => !string.IsNullOrEmpty(Source) && !Source.Contains('@');

    /// <summary>
    /// Gets whether <paramref name="other"/> is about the same stylesheet or script.
    /// </summary>
    /// <param name="other">The other tag.</param>
    public bool IsSameResource(ThemeResourceTag other)
        => IsScript == other.IsScript && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
}

using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// What an <see cref="ICourseFileImporter"/> made of a file.
/// </summary>
public sealed class CourseFileImport
{
    /// <summary>
    /// Gets the course item, not saved yet, with its title; <see langword="null"/> when the file was refused.
    /// </summary>
    public ContentItem Item { get; init; }

    /// <summary>
    /// Gets why the file was refused, or <see langword="null"/>.
    /// </summary>
    public LocalizedString Error { get; init; }

    /// <summary>
    /// Gets what the person should still do for learners to open the item, or <see langword="null"/>.
    /// </summary>
    public LocalizedString Warning { get; init; }

    /// <summary>
    /// Makes the result of a refused file.
    /// </summary>
    /// <param name="error">Why it was refused.</param>
    /// <returns>The result.</returns>
    public static CourseFileImport Refuse(LocalizedString error)
        => new() { Error = error };
}

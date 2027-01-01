using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Models;

/// <summary>
/// Shows published courses on a page of the site, such as its home page: the first courses of the catalog, of one
/// category or of all of them, with a link to the full catalog.
/// </summary>
public sealed class CourseListPart : ContentPart
{
    /// <summary>
    /// The most courses a list shows; the catalog has the rest.
    /// </summary>
    public const int MaximumCount = 24;

    /// <summary>
    /// Gets or sets the heading over the courses; empty shows none.
    /// </summary>
    public string Heading { get; set; }

    /// <summary>
    /// Gets or sets the category whose courses, and those of the categories under it, are shown; empty shows every
    /// course.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets how many courses are shown, at most <see cref="MaximumCount"/>.
    /// </summary>
    public int Count { get; set; } = 6;
}

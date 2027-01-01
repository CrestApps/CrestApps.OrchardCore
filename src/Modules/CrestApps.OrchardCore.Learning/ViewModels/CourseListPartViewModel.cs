using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.ViewModels;

/// <summary>
/// The course list part: its editor and the courses it shows.
/// </summary>
public class CourseListPartViewModel
{
    /// <summary>
    /// Gets or sets the heading over the courses.
    /// </summary>
    public string Heading { get; set; }

    /// <summary>
    /// Gets or sets the category shown, or <see langword="null"/> for every course.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets how many courses are shown.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the categories to choose from in the editor; empty when courses have none.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets the courses and how many there are in all.
    /// </summary>
    [BindNever]
    public CourseCatalogViewModel Catalog { get; set; }
}

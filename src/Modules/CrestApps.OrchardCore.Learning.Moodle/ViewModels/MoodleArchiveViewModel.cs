using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The list of the archive.
/// </summary>
public class MoodleArchiveViewModel
{
    /// <summary>
    /// Gets or sets the text to look for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the course.
    /// </summary>
    public string Course { get; set; }

    /// <summary>
    /// Gets or sets the kind of activity.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the courses with something in the archive.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Courses { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds of activities.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<MoodleArchiveRow> List { get; set; }
}

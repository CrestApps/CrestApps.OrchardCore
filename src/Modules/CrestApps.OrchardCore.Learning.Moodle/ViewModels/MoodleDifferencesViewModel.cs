using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The differences a comparison found.
/// </summary>
public class MoodleDifferencesViewModel
{
    /// <summary>
    /// Gets or sets the id of the comparison.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets which differences to show.
    /// </summary>
    public MoodleDifferenceState State { get; set; }

    /// <summary>
    /// Gets or sets the kind of record to show.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the course to show.
    /// </summary>
    public string Course { get; set; }

    /// <summary>
    /// Gets or sets the comparison.
    /// </summary>
    [BindNever]
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets whether differences can be accepted. A comparison that is signed off stays as it is.
    /// </summary>
    [BindNever]
    public bool CanChange { get; set; }

    /// <summary>
    /// Gets or sets how many match.
    /// </summary>
    [BindNever]
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the states to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> States { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the courses to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Courses { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<MoodleDifferenceRow> List { get; set; }
}

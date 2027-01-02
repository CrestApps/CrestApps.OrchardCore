using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The records of a run.
/// </summary>
public class MoodleRecordsViewModel
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the kind of records listed, or <see langword="null"/> for all.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the outcome of the records listed, or <see langword="null"/> for any.
    /// </summary>
    public ImportOutcome? Outcome { get; set; }

    /// <summary>
    /// Gets or sets the reason of the records listed, or <see langword="null"/> for any.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the course in Moodle of the records listed, or <see langword="null"/> for all.
    /// </summary>
    public string Course { get; set; }

    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    [BindNever]
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the reason as a sentence.
    /// </summary>
    [BindNever]
    public string ReasonText { get; set; }

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the outcomes to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Outcomes { get; set; } = [];

    /// <summary>
    /// Gets or sets the courses to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Courses { get; set; } = [];

    /// <summary>
    /// Gets or sets the endings of the files the records can be downloaded as.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> Extensions { get; set; } = [];

    /// <summary>
    /// Gets or sets the records of the page.
    /// </summary>
    [BindNever]
    public AdminListContext<MoodleRecordRow> List { get; set; }
}

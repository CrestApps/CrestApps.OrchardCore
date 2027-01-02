using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The report of a run, and its summary for the owner.
/// </summary>
public class MoodleReportViewModel
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the source, or <see langword="null"/> when it was deleted.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the numbers and reasons.
    /// </summary>
    public MoodleReport Report { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the records can still be listed. A later run takes over those it looks at,
    /// and the ones of a dry run are deleted after a while.
    /// </summary>
    public bool HasRecords { get; set; }

    /// <summary>
    /// Gets or sets the courses here by their ids in Moodle.
    /// </summary>
    public IReadOnlyDictionary<string, string> CourseItems { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the names of the people who marked something as done.
    /// </summary>
    public IReadOnlyDictionary<string, string> UserNames { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the endings of the files the records can be downloaded as.
    /// </summary>
    public IReadOnlyList<string> Extensions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the plan of this site has room for what a dry run found. Empty without a plan.
    /// </summary>
    public IReadOnlyList<MoodlePlanRoom> PlanRooms { get; set; } = [];

    /// <summary>
    /// Gets how many things there are to finish.
    /// </summary>
    public int TodoCount => Report.Todos.Sum(group => group.Items.Count);

    /// <summary>
    /// Gets how many of them are done.
    /// </summary>
    public int DoneCount => Report.Todos.Sum(group => group.Items.Count(item => item.Mark is not null));
}

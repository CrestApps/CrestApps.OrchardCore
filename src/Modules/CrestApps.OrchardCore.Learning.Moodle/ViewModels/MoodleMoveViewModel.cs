using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One move: its backups, its answers and its runs.
/// </summary>
public class MoodleMoveViewModel
{
    /// <summary>
    /// Gets or sets the source.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the upload form.
    /// </summary>
    public MoodleUploadViewModel Upload { get; set; }

    /// <summary>
    /// Gets or sets the newest saved answers, or <see langword="null"/>.
    /// </summary>
    public MoodleMapping Mapping { get; set; }

    /// <summary>
    /// Gets or sets the run that has not ended, or <see langword="null"/>.
    /// </summary>
    public MoodleRunRow OpenRun { get; set; }

    /// <summary>
    /// Gets or sets whether the open run reads this source, which then can't change.
    /// </summary>
    public bool IsInUse { get; set; }

    /// <summary>
    /// Gets or sets the backups.
    /// </summary>
    public AdminListContext Files { get; set; }

    /// <summary>
    /// Gets or sets the runs.
    /// </summary>
    public AdminListContext Runs { get; set; }

    /// <summary>
    /// Gets or sets whether a run brought these backups, so there is something to compare.
    /// </summary>
    public bool CanCompare { get; set; }

    /// <summary>
    /// Gets or sets the last comparison, or <see langword="null"/>.
    /// </summary>
    public MoodleComparisonViewModel Comparison { get; set; }
}

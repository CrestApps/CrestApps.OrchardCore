using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One kind of record on the page of a run.
/// </summary>
public class MoodleRunStageViewModel
{
    /// <summary>
    /// Gets or sets the stage.
    /// </summary>
    public MoodleRunStage Stage { get; set; }

    /// <summary>
    /// Gets or sets the name of the kind.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets how many records are here now: new, updated, unchanged and found here.
    /// </summary>
    public long Carried { get; set; }

    /// <summary>
    /// Gets or sets how many records were left out.
    /// </summary>
    public long LeftOut { get; set; }

    /// <summary>
    /// Gets or sets how many records changed here and in Moodle.
    /// </summary>
    public long Conflicts { get; set; }

    /// <summary>
    /// Gets or sets how many records failed.
    /// </summary>
    public long Failed { get; set; }

    /// <summary>
    /// Gets how far the stage is, in percent.
    /// </summary>
    public int Percent
        => Stage.Status == MoodleRunStageStatus.Completed
            ? 100
            : Stage.Total is > 0 and var total ? (int)Math.Min(100, Stage.Position * 100 / total) : 0;
}

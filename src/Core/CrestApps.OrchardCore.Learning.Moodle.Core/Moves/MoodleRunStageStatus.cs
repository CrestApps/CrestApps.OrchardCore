namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Where a stage of a run stands. The values are stored, so they never change.
/// </summary>
public enum MoodleRunStageStatus
{
    /// <summary>
    /// The stage waits for its turn.
    /// </summary>
    Waiting = 0,

    /// <summary>
    /// The stage has begun.
    /// </summary>
    Running = 1,

    /// <summary>
    /// Every record of the stage was looked at.
    /// </summary>
    Completed = 2,

    /// <summary>
    /// The source can't have records of this kind, which is not the same as having none.
    /// </summary>
    NotInSource = 3,
}

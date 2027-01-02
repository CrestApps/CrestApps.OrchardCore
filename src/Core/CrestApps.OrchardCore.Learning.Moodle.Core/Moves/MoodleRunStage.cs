namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One kind of record of a run and how far the run is with it.
/// </summary>
public sealed class MoodleRunStage
{
    /// <summary>
    /// Gets or sets the kind, as in <see cref="IMoodleRecordCarrier.Kind"/>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public MoodleRunStageStatus Status { get; set; }

    /// <summary>
    /// Gets or sets how many records were looked at. A run that is taken up again goes on after them.
    /// </summary>
    public long Position { get; set; }

    /// <summary>
    /// Gets or sets how many records there are, once they were counted.
    /// </summary>
    public long? Total { get; set; }

    /// <summary>
    /// Gets or sets how many records failed.
    /// </summary>
    public long Failed { get; set; }
}

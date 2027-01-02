namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// That a person finished something by hand.
/// </summary>
public sealed class MoodleReviewMark
{
    /// <summary>
    /// Gets or sets how many records it was about then. More of them open it again.
    /// </summary>
    public long Count { get; set; }

    /// <summary>
    /// Gets or sets who finished it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime DoneUtc { get; set; }
}

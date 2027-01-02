namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;

/// <summary>
/// How much of one limit of this site's plan a dry run found that the move needs.
/// </summary>
public sealed class MoodleNeed
{
    /// <summary>
    /// Gets or sets the kind of limit.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets how much the move needs.
    /// </summary>
    public long Amount { get; set; }
}

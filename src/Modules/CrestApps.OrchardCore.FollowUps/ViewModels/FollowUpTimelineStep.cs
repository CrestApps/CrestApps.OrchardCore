using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// A step on the timeline, with its times in the reader's time zone.
/// </summary>
public class FollowUpTimelineStep
{
    /// <summary>
    /// Gets or sets the step.
    /// </summary>
    public FollowUpStep Step { get; set; }

    /// <summary>
    /// Gets or sets when the step is or was due, local.
    /// </summary>
    public DateTimeOffset Due { get; set; }

    /// <summary>
    /// Gets or sets when the step was sent, skipped or canceled, local, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? Completed { get; set; }

    /// <summary>
    /// Gets or sets whether this is the next step to send.
    /// </summary>
    public bool IsNext { get; set; }
}

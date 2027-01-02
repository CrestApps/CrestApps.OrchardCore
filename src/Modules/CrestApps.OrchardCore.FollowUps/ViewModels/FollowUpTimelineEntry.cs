using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// A follow-up on the timeline, with its times in the reader's time zone.
/// </summary>
public class FollowUpTimelineEntry
{
    /// <summary>
    /// Gets or sets the follow-up.
    /// </summary>
    public FollowUp FollowUp { get; set; }

    /// <summary>
    /// Gets or sets the kind's display name.
    /// </summary>
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets the recipient's name, or <see langword="null"/>.
    /// </summary>
    public string RecipientName { get; set; }

    /// <summary>
    /// Gets or sets the time the steps are counted from, or back from, local.
    /// </summary>
    public DateTimeOffset Anchor { get; set; }

    /// <summary>
    /// Gets or sets the name of who scheduled it, or <see langword="null"/>.
    /// </summary>
    public string ScheduledByName { get; set; }

    /// <summary>
    /// Gets or sets the name of who paused or canceled it, or <see langword="null"/>.
    /// </summary>
    public string ChangedByName { get; set; }

    /// <summary>
    /// Gets or sets whether its steps can't go out, because the kind's send window is never open.
    /// </summary>
    public bool NeverOpen { get; set; }

    /// <summary>
    /// Gets or sets whether its steps wait because no feature that is turned on sends them.
    /// </summary>
    public bool NothingSends { get; set; }

    /// <summary>
    /// Gets or sets when it was completed or canceled, local, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? Closed { get; set; }

    /// <summary>
    /// Gets or sets when it was paused, local, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? Paused { get; set; }

    /// <summary>
    /// Gets or sets when the next step is tried again after a failed try, local, or <see langword="null"/> when no try
    /// failed.
    /// </summary>
    public DateTimeOffset? NextTry { get; set; }

    /// <summary>
    /// Gets or sets the steps.
    /// </summary>
    public IList<FollowUpTimelineStep> Steps { get; set; } = [];
}

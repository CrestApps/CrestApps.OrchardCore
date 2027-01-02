namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// The site's settings of one kind of follow-up: whether it is on, its schedule and its send window. A kind without
/// saved settings uses the defaults its module registered.
/// </summary>
public sealed class FollowUpKindSettings
{
    /// <summary>
    /// Gets or sets whether follow-ups of the kind are scheduled and sent. When it is off, new follow-ups are not
    /// scheduled and the steps of open ones are skipped when they come due.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets how long after (or, for a kind that counts back, before) the anchor each step is due, such as 2, 5 and 10 days. It applies to follow-ups
    /// scheduled after it changes.
    /// </summary>
    public IList<TimeSpan> Offsets { get; set; } = [];

    /// <summary>
    /// Gets or sets when steps may be sent.
    /// </summary>
    public FollowUpSendWindow SendWindow { get; set; } = new();

    /// <summary>
    /// Copies the settings.
    /// </summary>
    /// <returns>A copy.</returns>
    public FollowUpKindSettings Clone()
        => new()
        {
            Enabled = Enabled,
            Offsets = [.. Offsets ?? []],
            SendWindow = SendWindow?.Clone() ?? new(),
        };
}

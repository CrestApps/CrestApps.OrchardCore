namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// When the steps of a kind of follow-up may be sent: a time of day in the site's time zone, and optionally the open
/// hours of a business hours schedule in its own time zone (which also leaves out weekends and holidays). A step that comes due outside the
/// window waits for its next opening.
/// </summary>
public sealed class FollowUpSendWindow
{
    /// <summary>
    /// Gets or sets the local time of day sending starts, or <see langword="null"/> for midnight.
    /// </summary>
    public TimeSpan? From { get; set; }

    /// <summary>
    /// Gets or sets the local time of day sending stops, or <see langword="null"/> for midnight at the end of the day.
    /// When it is earlier than <see cref="From"/>, the window runs past midnight.
    /// </summary>
    public TimeSpan? To { get; set; }

    /// <summary>
    /// Gets or sets the business hours schedule a step is only sent in, or <see langword="null"/> for none. It is read
    /// when the Business Hours feature is on, and doesn't apply while it is off.
    /// </summary>
    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets whether the window lets steps go at any time.
    /// </summary>
    public bool IsAlwaysOpen
        => (From is null || From == TimeSpan.Zero) && (To is null || To == TimeSpan.Zero) && string.IsNullOrEmpty(HoursScheduleId);

    /// <summary>
    /// Copies the window.
    /// </summary>
    /// <returns>A copy.</returns>
    public FollowUpSendWindow Clone()
        => new()
        {
            From = From,
            To = To,
            HoursScheduleId = HoursScheduleId,
        };
}

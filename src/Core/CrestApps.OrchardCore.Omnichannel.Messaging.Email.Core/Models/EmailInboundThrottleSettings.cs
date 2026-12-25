namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// How many emails one sender may send an address in a time window before the rest are quarantined, so a mail loop with
/// another system, an autoresponder or a flood from one sender cannot fill the workspace or the service desk.
/// </summary>
public sealed class EmailInboundThrottleSettings
{
    /// <summary>
    /// The window used when none is set, in minutes.
    /// </summary>
    public const int DefaultWindowMinutes = 15;

    /// <summary>
    /// The longest window, in minutes (a day).
    /// </summary>
    public const int MaxWindowMinutes = 1440;

    /// <summary>
    /// The most emails a window may allow.
    /// </summary>
    public const int MaxAllowed = 1000;

    /// <summary>
    /// Gets or sets how many emails one sender may send the address in <see cref="WindowMinutes"/>; the next ones are
    /// quarantined. Zero turns the throttle off.
    /// </summary>
    public int MaxMessages { get; set; }

    /// <summary>
    /// Gets or sets the length of the window, in minutes.
    /// </summary>
    public int WindowMinutes { get; set; } = DefaultWindowMinutes;

    /// <summary>
    /// Gets a value indicating whether the throttle is on.
    /// </summary>
    public bool IsEnabled => MaxMessages > 0 && WindowMinutes > 0;
}

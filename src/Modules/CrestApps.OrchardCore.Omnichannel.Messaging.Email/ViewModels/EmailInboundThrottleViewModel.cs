namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;

/// <summary>
/// The editor of an address's inbound sender throttle, on its Email tab.
/// </summary>
public class EmailInboundThrottleViewModel
{
    /// <summary>
    /// Gets or sets how many emails one sender may send in the window; zero turns the throttle off.
    /// </summary>
    public int MaxMessages { get; set; }

    /// <summary>
    /// Gets or sets the window, in minutes.
    /// </summary>
    public int WindowMinutes { get; set; }
}

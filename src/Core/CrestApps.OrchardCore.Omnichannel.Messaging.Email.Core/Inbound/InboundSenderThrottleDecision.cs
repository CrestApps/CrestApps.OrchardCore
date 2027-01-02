namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// What the sender throttle decided about one email.
/// </summary>
/// <param name="IsThrottled">Whether the email is over the limit and must be quarantined.</param>
/// <param name="Count">How many emails the sender sent the address in the window, this one included.</param>
/// <param name="MaxMessages">The limit of the window.</param>
/// <param name="WindowMinutes">The window, in minutes.</param>
public sealed record InboundSenderThrottleDecision(bool IsThrottled, int Count, int MaxMessages, int WindowMinutes)
{
    /// <summary>
    /// The decision when the address has no throttle.
    /// </summary>
    public static InboundSenderThrottleDecision NotThrottled { get; } = new(false, 0, 0, 0);
}

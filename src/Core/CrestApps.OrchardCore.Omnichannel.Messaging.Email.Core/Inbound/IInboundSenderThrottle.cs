using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// The step of the inbound receiver that counts each sender's emails to an address and holds back the ones above the
/// address's limit (<see cref="EmailAddressSettings.InboundThrottle"/>), so a mail loop, an autoresponder or a flood from
/// one sender is quarantined with its cause instead of opening conversations and tickets.
/// </summary>
public interface IInboundSenderThrottle
{
    /// <summary>
    /// Counts one email from a sender to an address and says whether it is over the address's limit. The email is
    /// counted either way, so a sender who keeps sending stays held back until the window passes.
    /// </summary>
    /// <param name="address">The business's address the email was sent to.</param>
    /// <param name="settings">The address's email settings, with its throttle.</param>
    /// <param name="sender">The sender's address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the email is over the limit, and how many the sender sent in the window.</returns>
    Task<InboundSenderThrottleDecision> CheckAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, string sender, CancellationToken cancellationToken = default);
}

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

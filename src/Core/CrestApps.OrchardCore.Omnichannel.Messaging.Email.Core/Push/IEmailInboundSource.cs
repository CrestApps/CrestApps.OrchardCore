using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// A provider's mail API as an inbound source of email addresses (Microsoft Graph, Gmail), registered like the IMAP
/// reader and read by the same poller. The provider pushes a notification when mail arrives, which only asks for a read:
/// the mail itself is always fetched from the provider with the address's own sign-in, so a forged notification cannot
/// bring mail in. Every email is handed to <c>IEmailInboundReceiver</c>, and the source's cursor moves only once every
/// email it covers is committed.
/// </summary>
public interface IEmailInboundSource
{
    /// <summary>
    /// Gets the inbound mode of the addresses the source reads.
    /// </summary>
    EmailInboundMode Mode { get; }

    /// <summary>
    /// Gets the name the source's emails are received under, such as <c>graph</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Reads the mail that arrived in an address's mailbox since the cursor, and moves the cursor past it.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="settings">The address's email settings.</param>
    /// <param name="state">The address's mailbox state, with the cursor; the caller saves it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What the read found.</returns>
    Task<EmailMailboxReadResult> ReadAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, EmailMailboxSyncState state, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or renews the provider's push subscription of an address when it is missing or about to end.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="settings">The address's email settings.</param>
    /// <param name="state">The address's mailbox state, with the subscription; the caller saves it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>An error to show, or <see langword="null"/> when the subscription is in place (or the site has no public
    /// address yet, in which case the mailbox is read on a schedule only).</returns>
    Task<string> EnsureSubscriptionAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, EmailMailboxSyncState state, CancellationToken cancellationToken = default);
}

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;

/// <summary>
/// Says whether a channel's address can send bulk mail (a campaign, a newsletter to a list) the way mailbox providers
/// require, such as with the one-click unsubscribe headers Gmail and Yahoo ask of bulk senders. A feature that starts
/// bulk sends asks every check before it starts one, and warns in its editor.
/// </summary>
public interface IBulkSendCheck
{
    /// <summary>
    /// Returns why the address can't send bulk mail, or <see langword="null"/> when it can or the check isn't about its
    /// channel.
    /// </summary>
    /// <param name="channel">The channel, such as <c>Email</c>.</param>
    /// <param name="serviceAddress">The address the mail would be sent from.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The reason, for people, or <see langword="null"/>.</returns>
    Task<string> CheckAsync(string channel, string serviceAddress, CancellationToken cancellationToken = default);
}

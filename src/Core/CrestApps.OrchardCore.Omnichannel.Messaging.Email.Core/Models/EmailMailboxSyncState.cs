using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// How far one address's mailbox has been read, so each pass receives only the mail that arrived since the last one.
/// Kept apart from the address itself, so reading the mailbox never collides with someone editing the address. The
/// item identifier is the address's identifier.
/// </summary>
public sealed class EmailMailboxSyncState : CatalogItem
{
    /// <summary>
    /// Gets or sets the folder's <c>UIDVALIDITY</c> when it was last read. A different value means the server renumbered
    /// the folder, and reading starts again from the newest mail.
    /// </summary>
    public uint UidValidity { get; set; }

    /// <summary>
    /// Gets or sets the highest message UID received from the folder.
    /// </summary>
    public uint LastUid { get; set; }

    /// <summary>
    /// Gets or sets the folder the state belongs to, so pointing the address at another folder starts afresh.
    /// </summary>
    public string Folder { get; set; }

    /// <summary>
    /// Gets or sets the server the state belongs to, so pointing the address at another server starts afresh.
    /// </summary>
    public string Host { get; set; }

    /// <summary>
    /// Gets or sets when the mailbox was last read successfully.
    /// </summary>
    public DateTime? LastSucceededUtc { get; set; }

    /// <summary>
    /// Gets or sets when the last attempt to read the mailbox failed.
    /// </summary>
    public DateTime? LastFailedUtc { get; set; }

    /// <summary>
    /// Gets or sets why the last attempt failed, shown on the address so the operator can fix it.
    /// </summary>
    public string LastError { get; set; }

    /// <summary>
    /// Gets or sets how many attempts in a row have failed, which spaces out the next attempts.
    /// </summary>
    public int ConsecutiveFailures { get; set; }

    /// <summary>
    /// Gets or sets the emails the inbound receiver failed on, by UID, with how many reads have failed on each. Each read
    /// tries them again before the new mail, so a failure that passes (the database or the file store briefly out of
    /// reach) does not lose the email; one that keeps failing is passed over once it reaches its limit.
    /// </summary>
    public Dictionary<uint, int> RetryUids { get; set; } = [];

    /// <summary>
    /// Gets or sets where a push source (Microsoft Graph, Gmail) last read the mailbox up to: the delta link or the history
    /// id. It moves only once every email it covers is committed to the inbox.
    /// </summary>
    public string Cursor { get; set; }

    /// <summary>
    /// Gets or sets the push source the <see cref="Cursor"/> belongs to, so switching the address to another source starts
    /// afresh.
    /// </summary>
    public string CursorSource { get; set; }

    /// <summary>
    /// Gets or sets the emails a push source failed on, by the provider's message identifier, with how many reads have
    /// failed on each. The cursor moves past them, and each read tries them again before the new mail, until one that keeps
    /// failing is passed over once it reaches its limit.
    /// </summary>
    public Dictionary<string, int> RetryMessageIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the provider's identifier of the address's push subscription (a Graph subscription id).
    /// </summary>
    public string SubscriptionId { get; set; }

    /// <summary>
    /// Gets or sets when the push subscription (or Gmail watch) ends, so it is renewed before.
    /// </summary>
    public DateTime? SubscriptionExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets the secret the provider sends back with each notification of the subscription (Graph's client state),
    /// protected with the tenant's data protection keys.
    /// </summary>
    public string SubscriptionSecret { get; set; }

    /// <summary>
    /// Gets or sets when the address's OAuth sign-in stopped working. Every source and the sending that need it stay off
    /// until someone signs the address in again, which clears it.
    /// </summary>
    public DateTime? OAuthDisabledUtc { get; set; }

    /// <summary>
    /// Gets or sets why the OAuth sign-in stopped working, as the provider said it, without any token.
    /// </summary>
    public string OAuthDisabledReason { get; set; }
}

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Sends a follow-up's recipient a notice the way the site tells people things: a site user through Orchard's
/// notifications (as the kind's notification type, which each person chooses delivery for), and anyone else by e-mail
/// to the address their party has. It doesn't check whether the recipient asked not to be contacted: a kind whose recipients
/// may opt out checks that in its handler first (see <see cref="IFollowUpKindHandler"/>).
/// </summary>
public interface IFollowUpNoticeSender
{
    /// <summary>
    /// Sends a notice to the follow-up's recipient.
    /// </summary>
    /// <param name="notice">The notice.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// <see langword="true"/> when it was sent; <see langword="false"/> when the recipient can't be reached (no user,
    /// no e-mail address, or the e-mail could not be sent).
    /// </returns>
    Task<bool> SendAsync(FollowUpNotice notice, CancellationToken cancellationToken = default);
}

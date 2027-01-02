using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// Hears when an email is quarantined, released or dismissed, after the change is saved; workflows start from it.
/// </summary>
public interface IEmailQuarantineObserver
{
    /// <summary>
    /// An email was quarantined.
    /// </summary>
    /// <param name="item">The email.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task QuarantinedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// A quarantined email was released or dismissed.
    /// </summary>
    /// <param name="item">The email, with its new status.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task DecidedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default);
}

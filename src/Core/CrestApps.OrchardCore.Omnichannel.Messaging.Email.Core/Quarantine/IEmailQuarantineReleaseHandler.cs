using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// Receives the emails a holder quarantined when they are released. The inbound receiver is the built-in holder; a module
/// that quarantines email after it was received (the service desk, for automatic mail) registers its own.
/// </summary>
public interface IEmailQuarantineReleaseHandler
{
    /// <summary>
    /// Gets the holder's name, stored on the emails it quarantines (<see cref="EmailQuarantineItem.Holder"/>).
    /// </summary>
    string Holder { get; }

    /// <summary>
    /// Receives a released email.
    /// </summary>
    /// <param name="item">The email.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was received.</returns>
    Task<bool> ReleaseAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default);
}

using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// Takes some inbound emails away from the messaging workspace once they are received, such as the service desk taking
/// the mail of the addresses mapped to its desks. Each is asked in turn; the first that takes an email ends it, and the
/// workspace receives only the emails none takes. A consumer runs inside the inbox's processing, so an email it fails on
/// is retried from the durable inbox.
/// </summary>
public interface IEmailInboundConsumer
{
    /// <summary>
    /// Takes an email, or leaves it to the workspace.
    /// </summary>
    /// <param name="message">The email, as the channel stored it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the consumer took the email.</returns>
    Task<bool> ConsumeAsync(OmnichannelMessage message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells, without taking it or changing anything, whether the consumer takes an email, so other features that react
    /// to inbound mail, such as the automated (AI) agent, leave alone the mail it takes.
    /// </summary>
    /// <param name="message">The email, as the channel stored it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when <see cref="ConsumeAsync"/> would take the email.</returns>
    Task<bool> TakesAsync(OmnichannelMessage message, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}

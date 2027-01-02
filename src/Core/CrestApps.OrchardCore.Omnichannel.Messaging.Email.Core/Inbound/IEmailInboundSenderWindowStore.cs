using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// Keeps the senders' windows of the sender throttle.
/// </summary>
public interface IEmailInboundSenderWindowStore
{
    /// <summary>
    /// Finds a window.
    /// </summary>
    /// <param name="id">The window's identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The window, or <see langword="null"/>.</returns>
    Task<EmailInboundSenderWindow> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(EmailInboundSenderWindow window, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the windows whose newest email arrived before a time, in one batch.
    /// </summary>
    /// <param name="beforeUtc">The time.</param>
    /// <param name="batchSize">The most windows deleted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were deleted.</returns>
    Task<int> DeleteOlderThanAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default);
}

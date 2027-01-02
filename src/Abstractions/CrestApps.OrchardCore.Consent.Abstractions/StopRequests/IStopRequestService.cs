namespace CrestApps.OrchardCore.Consent.StopRequests;

/// <summary>
/// Keeps the messages that may be a request to stop until a person reads them.
/// </summary>
public interface IStopRequestService
{
    /// <summary>
    /// Keeps a message for somebody to read. A second message of the same address while the first is unread is added to
    /// it.
    /// </summary>
    /// <param name="request">The message.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The kept message.</returns>
    Task<StopRequest> AddAsync(StopRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Says whether a message of an address waits to be read.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    Task<bool> IsWaitingAsync(string address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a message.
    /// </summary>
    /// <param name="id">The message's id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The message, or <see langword="null"/>.</returns>
    Task<StopRequest> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the messages of an address, newest first.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The messages.</returns>
    Task<IReadOnlyList<StopRequest>> FindAsync(string address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the messages, oldest first when they wait and newest first otherwise.
    /// </summary>
    /// <param name="state">What was decided.</param>
    /// <param name="skip">The number of messages to leave out.</param>
    /// <param name="take">The most messages to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The messages, and how many there are.</returns>
    Task<(IReadOnlyList<StopRequest> Requests, int Count)> PageAsync(StopRequestState state, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records what a person decided. A request to stop is recorded with <see cref="IConsentService"/> for the channel
    /// it came on, as of the time it came.
    /// </summary>
    /// <param name="id">The message's id.</param>
    /// <param name="isStop">Whether it was a request to stop.</param>
    /// <param name="userId">Who decided it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="false"/> when the message is gone or was decided before.</returns>
    Task<bool> DecideAsync(string id, bool isStop, string userId, CancellationToken cancellationToken = default);
}

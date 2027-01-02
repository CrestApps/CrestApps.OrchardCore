using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// The quarantine of inbound email: emails held back with their cause (a sender over the address's throttle, automatic
/// mail a service desk does not answer, or a cause another module adds), until a person releases or dismisses them.
/// </summary>
public interface IEmailQuarantine
{
    /// <summary>
    /// Holds an email back.
    /// </summary>
    /// <param name="item">The email, its cause and its holder. Its identifier and date are set when empty.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The quarantined email.</returns>
    Task<EmailQuarantineItem> QuarantineAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a quarantined email.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The email, or <see langword="null"/>.</returns>
    Task<EmailQuarantineItem> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a held email: its holder receives it as if it had just arrived, without the check that held it back.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="decidedBy">The user name of whoever released it, or <see langword="null"/> for a workflow.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was released; <see langword="false"/> when it is not held or its holder is not enabled.</returns>
    Task<bool> ReleaseAsync(string id, string decidedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Dismisses a held email: it is never received.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="decidedBy">The user name of whoever dismissed it, or <see langword="null"/> for a workflow.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was dismissed; <see langword="false"/> when it is not held.</returns>
    Task<bool> DismissAsync(string id, string decidedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists quarantined emails, newest first.
    /// </summary>
    /// <param name="query">The search, cause and status to narrow the list to.</param>
    /// <param name="page">The page, from one.</param>
    /// <param name="pageSize">The page size, at most 200.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The page and the total count.</returns>
    Task<(IReadOnlyList<EmailQuarantineItem> Items, int Total)> PageAsync(EmailQuarantineQuery query, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes quarantined emails older than a time, held or decided, in one batch.
    /// </summary>
    /// <param name="beforeUtc">The time.</param>
    /// <param name="batchSize">The most emails deleted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were deleted.</returns>
    Task<int> PruneAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default);
}

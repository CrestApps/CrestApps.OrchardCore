using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Asks a database whether a number went to somebody else. Register one with
/// <c>AddReassignedNumberProvider&lt;T&gt;()</c>.
/// </summary>
public interface IReassignedNumberProvider
{
    /// <summary>
    /// Returns whether the site has an account with the database.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the number was given up after a day. An exception makes the answer unavailable.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="since">The day the person agreed.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<ReassignedNumberAnswer> AskAsync(PhoneNumber number, DateOnly since, CancellationToken cancellationToken = default);
}

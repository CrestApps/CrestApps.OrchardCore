using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;

/// <summary>
/// Hears when an address joins the suppression list, so a feature that keeps addresses (such as Mailing Lists, which marks
/// its members Cleaned) follows. It runs within the work that suppressed the address: work of its own belongs after that
/// work is committed, such as in a deferred task.
/// </summary>
public interface IEmailSuppressionObserver
{
    /// <summary>
    /// Called once an address was added to the suppression list; not when it was already there.
    /// </summary>
    /// <param name="address">The normalized address.</param>
    /// <param name="reason">Why it was suppressed.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>A task that completes when the observer is done.</returns>
    Task SuppressedAsync(string address, EmailSuppressionReason reason, CancellationToken cancellationToken = default);
}

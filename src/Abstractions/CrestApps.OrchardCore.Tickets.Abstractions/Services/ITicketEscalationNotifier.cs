using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Tells people about an escalation: the Notifications feature's notifications, when it is on.
/// </summary>
public interface ITicketEscalationNotifier
{
    /// <summary>
    /// Tells users that an escalation step ran on a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="step">The step.</param>
    /// <param name="userIds">The users.</param>
    /// <param name="breached">Whether the target was missed.</param>
    /// <param name="metric">The timer's metric.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were told.</returns>
    Task<int> NotifyAsync(ContentItem ticket, TicketEscalationStep step, IReadOnlyCollection<string> userIds, bool breached, string metric, CancellationToken cancellationToken = default);
}

using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Told when an escalation step ran, after the ticket is saved: workflows react to it.
/// </summary>
public interface ITicketEscalationObserver
{
    /// <summary>
    /// An escalation step ran on a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="run">What ran.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task StepRunAsync(ContentItem ticket, TicketEscalationStepRun run, CancellationToken cancellationToken = default);
}

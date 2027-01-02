using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Runs the escalation chains of a ticket's desk (<see cref="TicketEscalationChain"/>) when one of its service-level
/// targets is close or missed: each matching step does its actions once per timer.
/// </summary>
public interface ITicketEscalationService
{
    /// <summary>
    /// Runs the steps a timer's warning or breach starts on its ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="timerId">The service-level timer.</param>
    /// <param name="metric">The timer's metric.</param>
    /// <param name="breached">Whether the target was missed (otherwise it reached its warning point).</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The steps that ran now; a step that ran for the timer before doesn't run again.</returns>
    Task<IReadOnlyList<TicketEscalationStepRun>> RunAsync(string ticketId, string timerId, string metric, bool breached, CancellationToken cancellationToken = default);
}

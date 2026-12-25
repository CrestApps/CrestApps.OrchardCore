using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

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

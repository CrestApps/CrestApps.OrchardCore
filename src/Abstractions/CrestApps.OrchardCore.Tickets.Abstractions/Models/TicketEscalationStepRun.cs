namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// An escalation step that ran for a ticket's service-level timer.
/// </summary>
/// <param name="ChainId">The chain.</param>
/// <param name="StepId">The step.</param>
/// <param name="StepName">The step's name.</param>
/// <param name="TicketId">The ticket.</param>
/// <param name="TimerId">The service-level timer.</param>
/// <param name="Metric">The timer's metric.</param>
/// <param name="Trigger">What started it.</param>
/// <param name="NotifiedUserIds">The users told.</param>
/// <param name="Errors">What it couldn't do.</param>
public sealed record TicketEscalationStepRun(
    string ChainId,
    string StepId,
    string StepName,
    string TicketId,
    string TimerId,
    string Metric,
    TicketEscalationTrigger Trigger,
    IReadOnlyList<string> NotifiedUserIds,
    IReadOnlyList<string> Errors);

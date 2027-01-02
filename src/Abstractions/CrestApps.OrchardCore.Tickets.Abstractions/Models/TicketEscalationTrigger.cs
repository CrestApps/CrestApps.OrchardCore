namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What starts an escalation step.
/// </summary>
public enum TicketEscalationTrigger
{
    /// <summary>
    /// A target reached its warning point.
    /// </summary>
    Warning,

    /// <summary>
    /// A target was missed.
    /// </summary>
    Breach,
}

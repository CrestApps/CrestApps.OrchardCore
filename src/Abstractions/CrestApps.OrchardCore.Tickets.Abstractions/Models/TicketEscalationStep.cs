namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// A step of an escalation chain: what starts it and what it does.
/// </summary>
public sealed class TicketEscalationStep
{
    /// <summary>
    /// Gets or sets the step's id, stable across edits, which a ticket keeps once the step ran for a timer.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the step's name, written on the ticket's timeline when it runs.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the warning or the breach of a target starts the step.
    /// </summary>
    public TicketEscalationTrigger Trigger { get; set; }

    /// <summary>
    /// Gets or sets the metric whose target starts the step, such as <c>Resolution</c>; empty for any.
    /// </summary>
    public string Metric { get; set; }

    /// <summary>
    /// Gets or sets whether the leads (and managers) of the ticket's team are told.
    /// </summary>
    public bool NotifyTeamLead { get; set; }

    /// <summary>
    /// Gets or sets the users who are told.
    /// </summary>
    public List<string> NotifyUserIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the roles whose users are told.
    /// </summary>
    public List<string> NotifyRoles { get; set; } = [];

    /// <summary>
    /// Gets or sets the team the ticket moves to (unassigned, for that team to take); empty keeps the team.
    /// </summary>
    public string ReassignTeamId { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket's priority is raised to the next higher one.
    /// </summary>
    public bool RaisePriority { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket's escalation level is raised by one.
    /// </summary>
    public bool RaiseLevel { get; set; }
}

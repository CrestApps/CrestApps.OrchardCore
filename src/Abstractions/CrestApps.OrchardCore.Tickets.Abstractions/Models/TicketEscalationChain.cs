using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What a desk does when a ticket's service-level target is close or missed: a list of steps, each started by the warning
/// or the breach of a metric, each doing its actions once per timer (notify the team lead, notify users or roles, move
/// the ticket to a team, raise its priority, raise its escalation level).
/// </summary>
public sealed class TicketEscalationChain : CatalogItem, ITicketSettingsRecord
{
    /// <summary>
    /// Gets or sets the chain's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the desk whose tickets the chain escalates.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets whether the chain runs.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the steps.
    /// </summary>
    public List<TicketEscalationStep> Steps { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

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

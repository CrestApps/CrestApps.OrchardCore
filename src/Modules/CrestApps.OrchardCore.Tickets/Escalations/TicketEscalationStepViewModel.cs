using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// A step of the escalation chain editor.
/// </summary>
public class TicketEscalationStepViewModel
{
    public string Id { get; set; }

    public string Name { get; set; }

    public TicketEscalationTrigger Trigger { get; set; }

    public string Metric { get; set; }

    public bool NotifyTeamLead { get; set; }

    public List<string> NotifyUserIds { get; set; } = [];

    public List<string> NotifyRoles { get; set; } = [];

    public string ReassignTeamId { get; set; }

    public bool RaisePriority { get; set; }

    public bool RaiseLevel { get; set; }
}

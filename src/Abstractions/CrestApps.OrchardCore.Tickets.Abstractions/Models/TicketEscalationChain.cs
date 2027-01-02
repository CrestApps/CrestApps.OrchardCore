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

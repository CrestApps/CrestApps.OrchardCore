using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// The settings of <see cref="MoveChangeTask"/>.
/// </summary>
public class MoveChangeTaskViewModel
{
    /// <summary>
    /// Gets or sets the change's ticket id (Liquid).
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public ChangeState State { get; set; } = ChangeState.Assessment;
}

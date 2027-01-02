using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.ViewModels;

/// <summary>
/// The Change panel of the ticket page.
/// </summary>
public class ChangePanelViewModel
{
    /// <summary>
    /// Gets or sets the change's ticket.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ChangePart Part { get; set; }

    /// <summary>
    /// Gets or sets whether the person may move the change.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the person may make a standard change template of the change, which was approved.
    /// </summary>
    public bool CanMakeTemplate { get; set; }

    /// <summary>
    /// Gets or sets the states the person may move it to.
    /// </summary>
    public IReadOnlyList<ChangeState> Moves { get; set; } = [];

    /// <summary>
    /// Gets or sets the other changes planned at the same time on the same configuration items.
    /// </summary>
    public IReadOnlyList<ChangeOverlap> Overlaps { get; set; } = [];
}

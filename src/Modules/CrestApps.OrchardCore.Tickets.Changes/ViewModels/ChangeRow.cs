using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.ViewModels;

/// <summary>
/// A row of the change list.
/// </summary>
public sealed class ChangeRow
{
    /// <summary>
    /// Gets or sets the change's ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ChangePart Change { get; set; }

    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets whether the list shows standard change templates.
    /// </summary>
    public bool IsTemplateList { get; set; }

    /// <summary>
    /// Gets or sets whether the person may make changes from templates.
    /// </summary>
    public bool CanManage { get; set; }
}

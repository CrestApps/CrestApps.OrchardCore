using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// Which tickets a board of tickets shows.
/// </summary>
public class TicketBoardQueryViewModel
{
    /// <summary>
    /// Gets or sets the desks; none for every desk the viewer may see.
    /// </summary>
    public IList<string> DeskIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the teams; none for every team.
    /// </summary>
    public IList<string> TeamIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket types; none for every type.
    /// </summary>
    public IList<string> ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets whose tickets it shows: anybody's, the viewer's (<see cref="TicketAssignees.Me"/>) or nobody's
    /// (<see cref="TicketAssignees.Unassigned"/>).
    /// </summary>
    public string Assignee { get; set; }

    /// <summary>
    /// Gets or sets the order of the cards.
    /// </summary>
    public TicketSort Sort { get; set; }

    /// <summary>
    /// Gets or sets the desks to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Desks { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];
}

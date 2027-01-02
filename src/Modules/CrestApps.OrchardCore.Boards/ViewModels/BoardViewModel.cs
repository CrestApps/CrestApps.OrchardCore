using CrestApps.OrchardCore.Boards.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Boards.ViewModels;

/// <summary>
/// The editor of a board.
/// </summary>
public class BoardViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the board is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets who the board is for.
    /// </summary>
    public BoardSharing Sharing { get; set; }

    /// <summary>
    /// Gets or sets the team it is shared with.
    /// </summary>
    public string SharedWithTeamId { get; set; }

    /// <summary>
    /// Gets or sets where it is listed.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets the field the cards are grouped by in rows; empty for one row.
    /// </summary>
    public string SwimlaneField { get; set; }

    /// <summary>
    /// Gets or sets the columns, from left to right.
    /// </summary>
    public IList<BoardColumnViewModel> Columns { get; set; } = [];

    /// <summary>
    /// Gets or sets the statuses to choose from, in the source's order.
    /// </summary>
    [BindNever]
    public IList<BoardStatus> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the swimlane fields to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> SwimlaneFields { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may share boards of the source with everybody or a team.
    /// </summary>
    [BindNever]
    public bool CanShare { get; set; }

    /// <summary>
    /// Gets or sets the name of the source's records, such as tickets, for the hints.
    /// </summary>
    [BindNever]
    public string RecordsName { get; set; }
}

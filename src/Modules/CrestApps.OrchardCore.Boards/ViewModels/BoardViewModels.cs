using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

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

/// <summary>
/// A column in the board editor.
/// </summary>
public class BoardColumnViewModel
{
    /// <summary>
    /// Gets or sets the column's id; empty for a new column.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public IList<string> StatusIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the status a dropped card gets; empty asks.
    /// </summary>
    public string DefaultStatusId { get; set; }

    /// <summary>
    /// Gets or sets the most cards it should hold.
    /// </summary>
    public int? Limit { get; set; }
}

/// <summary>
/// The list of boards.
/// </summary>
public class BoardsIndexViewModel
{
    /// <summary>
    /// Gets or sets the boards the user may open.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets the source the list is narrowed to, if any.
    /// </summary>
    [BindNever]
    public IBoardSource Source { get; set; }

    /// <summary>
    /// Gets or sets the sources the user may create boards of.
    /// </summary>
    [BindNever]
    public IList<IBoardSource> CreatableSources { get; set; } = [];
}

/// <summary>
/// The page of a board.
/// </summary>
public class BoardPageViewModel
{
    /// <summary>
    /// Gets or sets the board.
    /// </summary>
    public Board Board { get; set; }

    /// <summary>
    /// Gets or sets the board's source.
    /// </summary>
    public IBoardSource Source { get; set; }

    /// <summary>
    /// Gets or sets the other boards of the source the user may open.
    /// </summary>
    public IList<Board> Boards { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may arrange the board.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the address of the hub that pings the board when cards change, if the source has one.
    /// </summary>
    public string HubUrl { get; set; }

    /// <summary>
    /// Gets or sets whether the user pinned the board to their admin menu.
    /// </summary>
    public bool IsPinned { get; set; }
}

/// <summary>
/// The actions of a board's row.
/// </summary>
public class BoardRowViewModel
{
    /// <summary>
    /// Gets or sets the board.
    /// </summary>
    public Board Board { get; set; }

    /// <summary>
    /// Gets or sets the name of the menu the board can be pinned under, if any.
    /// </summary>
    public string MenuName { get; set; }

    /// <summary>
    /// Gets or sets whether the user may arrange or delete it.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the user pinned it to their admin menu.
    /// </summary>
    public bool IsPinned { get; set; }
}

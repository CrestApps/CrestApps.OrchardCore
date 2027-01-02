using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;

namespace CrestApps.OrchardCore.Boards.ViewModels;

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

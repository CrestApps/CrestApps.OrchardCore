using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.ViewModels;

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

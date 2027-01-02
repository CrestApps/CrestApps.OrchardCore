using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// The permissions of the Boards module. A board source may name its own permissions instead
/// (<see cref="Services.IBoardSource.ManageSharedPermission"/>, <see cref="Services.IBoardSource.ManageOwnPermission"/>),
/// as Tickets does for ticket boards.
/// </summary>
public static class BoardsPermissions
{
    /// <summary>
    /// Create, arrange and delete boards shared with everybody or a team.
    /// </summary>
    public static readonly Permission ManageBoards = new(
        "ManageBoards",
        LocalizationSource.Create("Manage shared boards", typeof(BoardsPermissions)));

    /// <summary>
    /// Create, arrange and delete one's own personal boards.
    /// </summary>
    public static readonly Permission ManageOwnBoards = new(
        "ManageOwnBoards",
        LocalizationSource.Create("Manage my own boards", typeof(BoardsPermissions)),
        [ManageBoards]);
}

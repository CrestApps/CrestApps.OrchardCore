namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// Who a board is for.
/// </summary>
public enum BoardSharing
{
    /// <summary>
    /// Only the user who keeps it.
    /// </summary>
    Personal,

    /// <summary>
    /// The members of a team.
    /// </summary>
    Team,

    /// <summary>
    /// Everybody who may see the source's records.
    /// </summary>
    Everybody,
}

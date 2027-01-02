namespace CrestApps.OrchardCore.Tickets.Boards;

/// <summary>
/// The fields a ticket board's cards can be grouped in swimlanes by.
/// </summary>
public static class TicketBoardLanes
{
    /// <summary>
    /// The ticket's priority.
    /// </summary>
    public const string Priority = "Priority";

    /// <summary>
    /// Who the ticket is assigned to.
    /// </summary>
    public const string Assignee = "Assignee";

    /// <summary>
    /// The ticket's team.
    /// </summary>
    public const string Team = "Team";
}

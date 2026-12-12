namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// How a ticket relates to a linked record. The kind is an open string; these are the built-in ones.
/// </summary>
public static class TicketLinkKinds
{
    /// <summary>
    /// Related.
    /// </summary>
    public const string Related = "Related";

    /// <summary>
    /// The linked ticket is this one's parent.
    /// </summary>
    public const string Parent = "Parent";

    /// <summary>
    /// The linked ticket is this one's child.
    /// </summary>
    public const string Child = "Child";

    /// <summary>
    /// This ticket asks the same as the linked one.
    /// </summary>
    public const string Duplicate = "Duplicate";

    /// <summary>
    /// This ticket follows up the linked, closed one.
    /// </summary>
    public const string FollowUpOf = "FollowUpOf";

    /// <summary>
    /// The linked ticket is the problem behind this one, an incident of it: solving the problem solves this ticket too.
    /// </summary>
    public const string Problem = "Problem";

    /// <summary>
    /// The linked ticket is an incident of this one, its problem: the inverse of <see cref="Problem"/>, as a problem reads
    /// its incidents' links in the shared record links.
    /// </summary>
    public const string Incident = "Incident";

    /// <summary>
    /// The linked ticket asks the same as this one: the inverse of <see cref="Duplicate"/>.
    /// </summary>
    public const string DuplicatedBy = "DuplicatedBy";

    /// <summary>
    /// The linked ticket follows this one up: the inverse of <see cref="FollowUpOf"/>.
    /// </summary>
    public const string FollowedUpBy = "FollowedUpBy";
}
